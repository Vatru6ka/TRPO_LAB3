using autotrek.Data;
using autotrek.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace autotrek.Controllers;

/// <summary>
/// Общие помощники для защищённых методов: проверка X-User-Id, единый формат ошибок,
/// разбор UUID из пути и распознавание нарушений уникальности в PostgreSQL.
/// </summary>
public abstract class ApiControllerBase : ControllerBase
{
    protected readonly AppDbContext Db;
    protected ApiControllerBase(AppDbContext db) => Db = db;

    public const string RoleUser = "USER";
    public const string RoleOperator = "OPERATOR";
    public const string RoleAdmin = "ADMIN";

    // ---------- Ошибки в формате { "error": { code, message, details } } ----------

    protected ObjectResult Error(int status, string code, string message, List<ErrorDetail>? details = null) =>
        StatusCode(status, new ApiErrorResponse(new ApiErrorBody(code, message, details)));

    protected ObjectResult ValidationError(List<ErrorDetail> details) =>
        Error(StatusCodes.Status400BadRequest, "VALIDATION_ERROR", "Переданные данные не прошли проверку", details);

    protected ObjectResult ValidationError(string field, string message) =>
        ValidationError(new List<ErrorDetail> { new(field, message) });

    protected ObjectResult UnauthorizedError(string message = "Нет действующего сеанса или заголовка X-User-Id") =>
        Error(StatusCodes.Status401Unauthorized, "UNAUTHORIZED", message);

    protected ObjectResult ForbiddenError(string message) =>
        Error(StatusCodes.Status403Forbidden, "FORBIDDEN", message);

    protected ObjectResult AdminOnly() => ForbiddenError("Доступ разрешён только Администратору");

    protected ObjectResult VehicleNotFound() =>
        Error(StatusCodes.Status404NotFound, "VEHICLE_NOT_FOUND", "Транспортное средство не найдено");

    protected ObjectResult RecordNotFound() =>
        Error(StatusCodes.Status404NotFound, "RECORD_NOT_FOUND", "Указанная запись ТО у этого ТС отсутствует");

    protected ObjectResult AccountNotFound(string message = "Учётная запись с указанной ролью не найдена") =>
        Error(StatusCodes.Status404NotFound, "ACCOUNT_NOT_FOUND", message);

    protected ObjectResult EmailExists() =>
        Error(StatusCodes.Status409Conflict, "EMAIL_ALREADY_EXISTS", "Email уже занят");

    protected ObjectResult PlateExists() =>
        Error(StatusCodes.Status409Conflict, "PLATE_EXISTS", "Госномер уже присвоен другому ТС");

    // ---------- Текущая учётная запись по заголовку X-User-Id ----------

    /// <summary>
    /// Возвращает вошедшую учётную запись или ошибку 401.
    /// Учётка должна существовать, иметь is_logged_in = true и не быть заблокированной.
    /// Проверка выполняется заново при каждом запросе.
    /// </summary>
    protected async Task<(Account? Account, IActionResult? Error)> GetCurrentAccountAsync()
    {
        if (!Request.Headers.TryGetValue("X-User-Id", out var raw) ||
            !Guid.TryParse(raw.FirstOrDefault(), out var userId))
        {
            return (null, UnauthorizedError("Нет заголовка X-User-Id или он некорректен"));
        }

        var acc = await Db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == userId);
        if (acc is null || !acc.IsLoggedIn || acc.IsBlocked)
            return (null, UnauthorizedError("Учётная запись не найдена или вход не выполнен"));

        return (acc, null);
    }

    // ---------- Параметры пути ----------

    /// <summary>Разбирает UUID из пути. При ошибке добавляет запись в details.</summary>
    protected static Guid ParsePathId(string? raw, string name, List<ErrorDetail> details)
    {
        if (Guid.TryParse(raw, out var id)) return id;
        details.Add(new ErrorDetail(name, "Ожидается UUID"));
        return Guid.Empty;
    }

    // ---------- Уникальность ----------

    /// <summary>True, если исключение вызвано нарушением UNIQUE (SQLSTATE 23505).</summary>
    protected static bool IsUniqueViolation(DbUpdateException ex, out string? constraint)
    {
        if (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            constraint = pg.ConstraintName;
            return true;
        }
        constraint = null;
        return false;
    }
}
