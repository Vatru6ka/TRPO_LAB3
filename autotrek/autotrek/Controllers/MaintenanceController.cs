using System.Text.Json;
using autotrek.Data;
using autotrek.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace autotrek.Controllers;

/// <summary>Методы 12–15: история технического обслуживания ТС.</summary>
[ApiController]
[Route("api/v1/vehicles/{vehicleId}/maintenance")]
[Produces("application/json")]
public class MaintenanceController : ApiControllerBase
{
    public MaintenanceController(AppDbContext db) : base(db) { }

    private static readonly string[] RecordFields = { "serviceDate", "mileageKm", "description" };

    /// <summary>
    /// Проверяет, что ТС существует и что у вызывающего есть к нему доступ.
    /// Пользователь — только свои ТС (и только чтение), Оператор — закреплённые за ним, Администратор — любые.
    /// Назначение Оператора читается из БД при каждом запросе.
    /// </summary>
    private async Task<IActionResult?> CheckVehicleAccessAsync(Account me, Guid vehicleId, bool write)
    {
        var vehicle = await Db.Vehicles.AsNoTracking()
            .Where(v => v.Id == vehicleId)
            .Select(v => new { v.OwnerId, v.OperatorId })
            .FirstOrDefaultAsync();

        if (vehicle is null) return VehicleNotFound();

        return me.Role switch
        {
            RoleAdmin => null,
            RoleOperator when vehicle.OperatorId == me.Id => null,
            RoleOperator => ForbiddenError("ТС не закреплено за Оператором"),
            RoleUser when !write && vehicle.OwnerId == me.Id => null,
            RoleUser when write => ForbiddenError("Пользователь не может изменять записи о ТО"),
            _ => ForbiddenError("ТС не принадлежит Пользователю")
        };
    }

    private static object ToDto(MaintenanceRecord r) => new
    {
        id = r.Id,
        serviceDate = r.ServiceDate.ToString("yyyy-MM-dd"),
        mileageKm = r.MileageKm,
        description = r.Description
    };

    /// <summary>12. Просмотр записей о техническом обслуживании (от новых к старым).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List(string vehicleId)
    {
        var (me, authError) = await GetCurrentAccountAsync();
        if (authError is not null) return authError;

        var details = new List<ErrorDetail>();
        var vid = ParsePathId(vehicleId, "vehicleId", details);
        if (details.Count > 0) return ValidationError(details);

        var accessError = await CheckVehicleAccessAsync(me!, vid, write: false);
        if (accessError is not null) return accessError;

        var records = await Db.MaintenanceRecords.AsNoTracking()
            .Where(r => r.VehicleId == vid)
            .OrderByDescending(r => r.ServiceDate)
            .ThenByDescending(r => r.CreatedAt)
            .ToListAsync();

        return Ok(new ApiSuccess<object>(records.Select(ToDto)));
    }

    /// <summary>13. Создание записи о ТО.</summary>
    /// <remarks>Пробег в записи — показания на дату ТО, текущую телеметрию он не меняет.</remarks>
    [HttpPost]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Create(string vehicleId, [FromBody] JsonElement? body)
    {
        var (me, authError) = await GetCurrentAccountAsync();
        if (authError is not null) return authError;

        var details = new List<ErrorDetail>();
        var vid = ParsePathId(vehicleId, "vehicleId", details);
        if (details.Count > 0) return ValidationError(details);

        if (me!.Role == RoleUser) return ForbiddenError("Пользователь не может изменять записи о ТО");

        var b = JsonBody.From(body);
        if (b is null) return ValidationError("body", "Ожидается JSON-объект");

        b.RejectUnknown(RecordFields);
        var date = b.Date("serviceDate", true);
        var mileage = b.Int("mileageKm", true, 0, int.MaxValue, "Целое число не меньше 0");
        var description = b.String("description", true, 1, 1000, "Описание от 1 до 1000 символов");
        if (b.Errors.Count > 0) return ValidationError(b.Errors);

        var accessError = await CheckVehicleAccessAsync(me, vid, write: true);
        if (accessError is not null) return accessError;

        var now = DateTime.UtcNow;
        var record = new MaintenanceRecord
        {
            Id = Guid.NewGuid(),
            VehicleId = vid,
            ServiceDate = date!.Value,
            MileageKm = mileage!.Value,
            Description = description!,
            CreatedAt = now,
            UpdatedAt = now
        };

        Db.MaintenanceRecords.Add(record);
        await Db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, new ApiSuccess<object>(new { id = record.Id }));
    }

    /// <summary>14. Редактирование записи о ТО.</summary>
    /// <remarks>Хотя бы одно поле. Перенос записи на другое ТС запрещён (vehicleId в теле не принимается).</remarks>
    [HttpPatch("{recordId}")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(string vehicleId, string recordId, [FromBody] JsonElement? body)
    {
        var (me, authError) = await GetCurrentAccountAsync();
        if (authError is not null) return authError;

        var details = new List<ErrorDetail>();
        var vid = ParsePathId(vehicleId, "vehicleId", details);
        var rid = ParsePathId(recordId, "recordId", details);
        if (details.Count > 0) return ValidationError(details);

        if (me!.Role == RoleUser) return ForbiddenError("Пользователь не может изменять записи о ТО");

        var b = JsonBody.From(body);
        if (b is null) return ValidationError("body", "Ожидается JSON-объект");

        b.RejectUnknown(RecordFields);
        b.RequireAny(RecordFields);
        var date = b.Date("serviceDate", false);
        var mileage = b.Int("mileageKm", false, 0, int.MaxValue, "Целое число не меньше 0");
        var description = b.String("description", false, 1, 1000, "Описание от 1 до 1000 символов");
        if (b.Errors.Count > 0) return ValidationError(b.Errors);

        var accessError = await CheckVehicleAccessAsync(me, vid, write: true);
        if (accessError is not null) return accessError;

        // Запись должна принадлежать именно этому ТС.
        var record = await Db.MaintenanceRecords.FirstOrDefaultAsync(r => r.Id == rid && r.VehicleId == vid);
        if (record is null) return RecordNotFound();

        if (date is not null) record.ServiceDate = date.Value;
        if (mileage is not null) record.MileageKm = mileage.Value;
        if (description is not null) record.Description = description;
        record.UpdatedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();

        return Ok(new ApiSuccess<object>(new { id = record.Id }));
    }

    /// <summary>15. Удаление записи о ТО.</summary>
    [HttpDelete("{recordId}")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(string vehicleId, string recordId)
    {
        var (me, authError) = await GetCurrentAccountAsync();
        if (authError is not null) return authError;

        var details = new List<ErrorDetail>();
        var vid = ParsePathId(vehicleId, "vehicleId", details);
        var rid = ParsePathId(recordId, "recordId", details);
        if (details.Count > 0) return ValidationError(details);

        if (me!.Role == RoleUser) return ForbiddenError("Пользователь не может изменять записи о ТО");

        var accessError = await CheckVehicleAccessAsync(me, vid, write: true);
        if (accessError is not null) return accessError;

        var deleted = await Db.MaintenanceRecords
            .Where(r => r.Id == rid && r.VehicleId == vid)
            .ExecuteDeleteAsync();
        if (deleted == 0) return RecordNotFound();

        return Ok(new ApiSuccess<object>(new { deleted = true }));
    }
}
