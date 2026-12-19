using System.Text.Json;
using autotrek.Data;
using autotrek.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace autotrek.Controllers;

/// <summary>Методы 17–19: управление учётными записями Операторов. Только Администратор.</summary>
[ApiController]
[Route("api/v1/operators")]
[Produces("application/json")]
public class OperatorsController : ApiControllerBase
{
    public OperatorsController(AppDbContext db) : base(db) { }

    /// <summary>17. Список Операторов (включая заблокированных).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List()
    {
        var (me, authError) = await GetCurrentAccountAsync();
        if (authError is not null) return authError;
        if (me!.Role != RoleAdmin) return AdminOnly();

        var operators = await Db.Accounts.AsNoTracking()
            .Where(a => a.Role == RoleOperator)
            .OrderBy(a => a.CreatedAt).ThenBy(a => a.Email)
            .Select(a => new
            {
                id = a.Id,
                fullName = a.FullName,
                email = a.Email,
                phone = a.Phone,
                isBlocked = a.IsBlocked
            })
            .ToListAsync();

        return Ok(new ApiSuccess<object>(operators));
    }

    /// <summary>18. Создание Оператора.</summary>
    /// <remarks>Email не подтверждён: владелец учётки подтверждает его через п. 2, затем входит.</remarks>
    [HttpPost]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] JsonElement? body)
    {
        var (me, authError) = await GetCurrentAccountAsync();
        if (authError is not null) return authError;
        if (me!.Role != RoleAdmin) return AdminOnly();

        var b = JsonBody.From(body);
        if (b is null) return ValidationError("body", "Ожидается JSON-объект");

        b.RejectUnknown("email", "password", "fullName", "phone");
        var email = b.Email("email", true);
        var password = b.Password("password");
        var fullName = b.String("fullName", true, 1, 200, "ФИО от 1 до 200 символов");
        var phone = b.String("phone", false, 1, 20, "Телефон до 20 символов", out _, out _, allowNull: true);
        if (b.Errors.Count > 0) return ValidationError(b.Errors);

        if (await Db.Accounts.AnyAsync(a => a.Email == email))
            return EmailExists();

        var now = DateTime.UtcNow;
        var account = new Account
        {
            Id = Guid.NewGuid(),
            Email = email!,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password, 10),
            FullName = fullName!,
            Phone = phone,
            Role = RoleOperator,
            EmailConfirmed = false,
            IsLoggedIn = false,
            IsBlocked = false,
            CreatedAt = now,
            UpdatedAt = now
        };

        Db.Accounts.Add(account);
        try
        {
            await Db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex, out _))
        {
            return EmailExists();
        }

        return StatusCode(StatusCodes.Status201Created, new ApiSuccess<object>(new { id = account.Id }));
    }

    /// <summary>19. Редактирование и блокировка Оператора.</summary>
    /// <remarks>Блокировка завершает сеанс; после снятия блокировки нужен повторный вход.
    /// При смене email адрес нужно подтвердить заново.</remarks>
    [HttpPatch("{operatorId}")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(string operatorId, [FromBody] JsonElement? body)
    {
        var (me, authError) = await GetCurrentAccountAsync();
        if (authError is not null) return authError;
        if (me!.Role != RoleAdmin) return AdminOnly();

        var details = new List<ErrorDetail>();
        var id = ParsePathId(operatorId, "operatorId", details);
        if (details.Count > 0) return ValidationError(details);

        var b = JsonBody.From(body);
        if (b is null) return ValidationError("body", "Ожидается JSON-объект");

        string[] fields = { "fullName", "email", "phone", "isBlocked" };
        b.RejectUnknown(fields);
        b.RequireAny(fields);
        var fullName = b.String("fullName", false, 1, 200, "ФИО от 1 до 200 символов");
        var email = b.Email("email", false);
        var phone = b.String("phone", false, 1, 20, "Телефон до 20 символов", out var phonePresent, out _, allowNull: true);
        var isBlocked = b.Bool("isBlocked", false);
        if (b.Errors.Count > 0) return ValidationError(b.Errors);

        var op = await Db.Accounts.FirstOrDefaultAsync(a => a.Id == id && a.Role == RoleOperator);
        if (op is null) return AccountNotFound("Оператор с таким UUID не найден");

        if (email is not null && email != op.Email)
        {
            if (await Db.Accounts.AnyAsync(a => a.Email == email && a.Id != id))
                return EmailExists();
            op.Email = email;
            op.EmailConfirmed = false;
        }
        if (fullName is not null) op.FullName = fullName;
        if (phonePresent) op.Phone = phone;
        if (isBlocked is not null && isBlocked.Value != op.IsBlocked)
        {
            op.IsBlocked = isBlocked.Value;
            // Блокировка завершает сеанс, а после разблокировки требуется повторный вход.
            op.IsLoggedIn = false;
        }
        op.UpdatedAt = DateTime.UtcNow;

        try
        {
            await Db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex, out _))
        {
            return EmailExists();
        }

        return Ok(new ApiSuccess<object>(new { id = op.Id }));
    }
}
