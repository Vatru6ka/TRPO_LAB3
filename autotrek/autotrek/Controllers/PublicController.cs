using autotrek.Models;
using autotrek.Services;
using Microsoft.AspNetCore.Mvc;

namespace autotrek.Controllers;

[ApiController]
[Route("api/v1/public")]
[Produces("application/json")]
public class PublicController : ControllerBase
{
    /// <summary>8. Публичная информация и демонстрационное ТС (доступно без X-User-Id).</summary>
    /// <remarks>Данные владельцев и реальных автомобилей не передаются: пример задан в коде,
    /// предупреждения считаются той же функцией, что и для настоящих ТС.</remarks>
    [HttpGet("demo")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    public IActionResult GetDemo()
    {
        const int fuel = 15, mileage = 59800, criticalFuel = 20, nextService = 60000;

        return Ok(new ApiSuccess<object>(new
        {
            description = "Контроль топлива и пробега",
            vehicle = new
            {
                brand = "Toyota",
                model = "Camry",
                fuelLevelPercent = fuel,
                mileageKm = mileage,
                fuelWarning = VehicleWarnings.FuelWarning(fuel, criticalFuel),
                serviceStatus = VehicleWarnings.ServiceStatus(mileage, nextService)
            }
        }));
    }
}
