using autotrek.Data;
using autotrek.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace autotrek.Controllers;

[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class AccountAndVehiclesController : ControllerBase
{
    private readonly AppDbContext _db;
    public AccountAndVehiclesController(AppDbContext db) => _db = db;

    /// <summary>6. Данные своей учётной записи.</summary>
    [HttpGet("account")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetAccount([FromHeader(Name = "X-User-Id")] Guid? userId)
    {
        if (userId is null)
            return Unauthorized(new ApiErrorResponse(new ApiErrorBody("UNAUTHORIZED", "Нет заголовка X-User-Id")));

        var acc = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == userId.Value);
        if (acc is null || !acc.IsLoggedIn)
            return Unauthorized(new ApiErrorResponse(new ApiErrorBody("UNAUTHORIZED", "Учётная запись не найдена или вход не выполнен")));

        return Ok(new ApiSuccess<object>(new
        {
            id = acc.Id,
            email = acc.Email,
            fullName = acc.FullName,
            role = acc.Role,
            emailConfirmed = acc.EmailConfirmed,
            phone = acc.Phone
        }));
    }

    /// <summary>7. Список транспортных средств (с учётом роли и предупреждений).</summary>
    [HttpGet("vehicles")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetVehicles([FromHeader(Name = "X-User-Id")] Guid? userId)
    {
        if (userId is null)
            return Unauthorized(new ApiErrorResponse(new ApiErrorBody("UNAUTHORIZED", "Нет заголовка X-User-Id")));

        var acc = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == userId.Value);
        if (acc is null || !acc.IsLoggedIn)
            return Unauthorized(new ApiErrorResponse(new ApiErrorBody("UNAUTHORIZED", "Учётная запись не найдена или вход не выполнен")));

        IQueryable<Vehicle> query = _db.Vehicles.AsNoTracking();
        query = acc.Role switch
        {
            "USER" => query.Where(v => v.OwnerId == acc.Id),
            "OPERATOR" => query.Where(v => v.OperatorId == acc.Id),
            "ADMIN" => query,
            _ => query.Where(_ => false)
        };

        var vehicles = await query.ToListAsync();

        var data = vehicles.Select(v =>
        {
            string serviceStatus =
                v.MileageKm >= v.NextServiceMileageKm ? "OVERDUE" :
                v.MileageKm >= v.NextServiceMileageKm - 500 ? "SOON" : "OK";

            return new
            {
                id = v.Id,
                plateNumber = v.PlateNumber,
                brand = v.Brand,
                model = v.Model,
                fuelLevelPercent = v.FuelLevelPercent,
                mileageKm = v.MileageKm,
                fuelWarning = v.FuelLevelPercent <= v.CriticalFuelPercent,
                serviceStatus,
                updatedAt = v.LastTelemetryAt?.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
            };
        });

        return Ok(new ApiSuccess<object>(data));
    }
}