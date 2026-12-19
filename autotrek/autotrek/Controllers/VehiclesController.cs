using System.Text.Json;
using autotrek.Data;
using autotrek.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace autotrek.Controllers;

/// <summary>Методы 9–11: создание, изменение и удаление ТС. Только Администратор.</summary>
[ApiController]
[Route("api/v1/vehicles")]
[Produces("application/json")]
public class VehiclesController : ApiControllerBase
{
    public VehiclesController(AppDbContext db) : base(db) { }

    private static readonly string[] VehicleFields =
        { "plateNumber", "brand", "model", "ownerId", "operatorId", "criticalFuelPercent", "nextServiceMileageKm" };

    /// <summary>9. Создание транспортного средства.</summary>
    /// <remarks>Пробег и уровень топлива равны нулю, updatedAt = null до первого автоматического обновления.</remarks>
    [HttpPost]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] JsonElement? body)
    {
        var (me, authError) = await GetCurrentAccountAsync();
        if (authError is not null) return authError;
        if (me!.Role != RoleAdmin) return AdminOnly();

        var b = JsonBody.From(body);
        if (b is null) return ValidationError("body", "Ожидается JSON-объект");

        b.RejectUnknown(VehicleFields);
        var plate = b.String("plateNumber", true, 1, 15, "Госномер от 1 до 15 символов");
        var brand = b.String("brand", true, 1, 50, "Марка от 1 до 50 символов");
        var model = b.String("model", true, 1, 50, "Модель от 1 до 50 символов");
        var ownerId = b.Uuid("ownerId", true);
        var operatorId = b.Uuid("operatorId", false, out _, out _, allowNull: true);
        var critical = b.Int("criticalFuelPercent", false, 0, 100, "Целое число от 0 до 100");
        var nextService = b.Int("nextServiceMileageKm", true, 1, int.MaxValue, "Целое число больше нуля");
        if (b.Errors.Count > 0) return ValidationError(b.Errors);

        if (!await Db.Accounts.AnyAsync(a => a.Id == ownerId!.Value && a.Role == RoleUser))
            return AccountNotFound("Пользователь (ownerId) с ролью USER не найден");

        if (operatorId is not null &&
            !await Db.Accounts.AnyAsync(a => a.Id == operatorId.Value && a.Role == RoleOperator))
            return AccountNotFound("Оператор (operatorId) с ролью OPERATOR не найден");

        if (await Db.Vehicles.AnyAsync(v => v.PlateNumber == plate))
            return PlateExists();

        var now = DateTime.UtcNow;
        var vehicle = new Vehicle
        {
            Id = Guid.NewGuid(),
            PlateNumber = plate!,
            Brand = brand!,
            Model = model!,
            OwnerId = ownerId!.Value,
            OperatorId = operatorId,
            FuelLevelPercent = 0,
            MileageKm = 0,
            CriticalFuelPercent = (short)(critical ?? 15),
            NextServiceMileageKm = nextService!.Value,
            LastTelemetryAt = null,
            CreatedAt = now,
            UpdatedAt = now
        };

        Db.Vehicles.Add(vehicle);
        try
        {
            await Db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex, out _))
        {
            return PlateExists(); // гонка: номер заняли между проверкой и вставкой
        }

        return StatusCode(StatusCodes.Status201Created, new ApiSuccess<object>(new { id = vehicle.Id }));
    }

    /// <summary>10. Редактирование транспортного средства.</summary>
    /// <remarks>Передаётся хотя бы одно поле, остальные сохраняются. operatorId = null снимает назначение.
    /// Показания (топливо, пробег) вручную не задаются.</remarks>
    [HttpPatch("{vehicleId}")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(string vehicleId, [FromBody] JsonElement? body)
    {
        var (me, authError) = await GetCurrentAccountAsync();
        if (authError is not null) return authError;
        if (me!.Role != RoleAdmin) return AdminOnly();

        var details = new List<ErrorDetail>();
        var id = ParsePathId(vehicleId, "vehicleId", details);
        if (details.Count > 0) return ValidationError(details);

        var b = JsonBody.From(body);
        if (b is null) return ValidationError("body", "Ожидается JSON-объект");

        b.RejectUnknown(VehicleFields);
        b.RequireAny(VehicleFields);
        var plate = b.String("plateNumber", false, 1, 15, "Госномер от 1 до 15 символов");
        var brand = b.String("brand", false, 1, 50, "Марка от 1 до 50 символов");
        var model = b.String("model", false, 1, 50, "Модель от 1 до 50 символов");
        var ownerId = b.Uuid("ownerId", false);
        var operatorId = b.Uuid("operatorId", false, out var operatorPresent, out _, allowNull: true);
        var critical = b.Int("criticalFuelPercent", false, 0, 100, "Целое число от 0 до 100");
        var nextService = b.Int("nextServiceMileageKm", false, 1, int.MaxValue, "Целое число больше нуля");
        if (b.Errors.Count > 0) return ValidationError(b.Errors);

        var vehicle = await Db.Vehicles.FirstOrDefaultAsync(v => v.Id == id);
        if (vehicle is null) return VehicleNotFound();

        if (ownerId is not null &&
            !await Db.Accounts.AnyAsync(a => a.Id == ownerId.Value && a.Role == RoleUser))
            return AccountNotFound("Пользователь (ownerId) с ролью USER не найден");

        if (operatorId is not null &&
            !await Db.Accounts.AnyAsync(a => a.Id == operatorId.Value && a.Role == RoleOperator))
            return AccountNotFound("Оператор (operatorId) с ролью OPERATOR не найден");

        if (plate is not null && await Db.Vehicles.AnyAsync(v => v.PlateNumber == plate && v.Id != id))
            return PlateExists();

        if (plate is not null) vehicle.PlateNumber = plate;
        if (brand is not null) vehicle.Brand = brand;
        if (model is not null) vehicle.Model = model;
        if (ownerId is not null) vehicle.OwnerId = ownerId.Value;
        if (operatorPresent) vehicle.OperatorId = operatorId; // null снимает назначение
        if (critical is not null) vehicle.CriticalFuelPercent = (short)critical.Value;
        if (nextService is not null) vehicle.NextServiceMileageKm = nextService.Value;
        vehicle.UpdatedAt = DateTime.UtcNow;

        try
        {
            await Db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex, out _))
        {
            return PlateExists();
        }

        // Предупреждения не хранятся в БД: они пересчитываются при каждом чтении (п. 7),
        // поэтому новые пороги учитываются сразу.
        return Ok(new ApiSuccess<object>(new { id = vehicle.Id }));
    }

    /// <summary>11. Удаление транспортного средства.</summary>
    /// <remarks>Записи о ТО удаляются каскадно (ON DELETE CASCADE), учётки владельца и Оператора сохраняются.</remarks>
    [HttpDelete("{vehicleId}")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(string vehicleId)
    {
        var (me, authError) = await GetCurrentAccountAsync();
        if (authError is not null) return authError;
        if (me!.Role != RoleAdmin) return AdminOnly();

        var details = new List<ErrorDetail>();
        var id = ParsePathId(vehicleId, "vehicleId", details);
        if (details.Count > 0) return ValidationError(details);

        var deleted = await Db.Vehicles.Where(v => v.Id == id).ExecuteDeleteAsync();
        if (deleted == 0) return VehicleNotFound();

        return Ok(new ApiSuccess<object>(new { deleted = true }));
    }
}
