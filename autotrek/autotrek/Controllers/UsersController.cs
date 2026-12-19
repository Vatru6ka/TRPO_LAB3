using System.Text.Json;
using autotrek.Data;
using autotrek.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace autotrek.Controllers;

[ApiController]
[Route("api/v1/users")]
[Produces("application/json")]
public class UsersController : ApiControllerBase
{
    public UsersController(AppDbContext db) : base(db) { }

    private static readonly string[] ProfileFields = { "email", "phone", "fullName" };

    /// <summary>16. Редактирование профиля Пользователя (ФИО, email, телефон).</summary>
    /// <remarks>
    /// Оператор — только владельцев ТС, закреплённых за ним (одна строка vehicles содержит
    /// operator_id Оператора и owner_id Пользователя). Администратор — любого Пользователя.
    /// Любое другое поле (role, password, isBlocked, ...) отклоняет запрос целиком.
    /// Новый email требует повторного подтверждения.
    /// </remarks>
    [HttpPatch("{userId}")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateProfile(string userId, [FromBody] JsonElement? body)
    {
        var (me, authError) = await GetCurrentAccountAsync();
        if (authError is not null) return authError;

        var details = new List<ErrorDetail>();
        var targetId = ParsePathId(userId, "userId", details);
        if (details.Count > 0) return ValidationError(details);

        if (me!.Role == RoleUser) return ForbiddenError("Пользователь не может редактировать профили");

        var b = JsonBody.From(body);
        if (b is null) return ValidationError("body", "Ожидается JSON-объект");

        b.RejectUnknown(ProfileFields);
        b.RequireAny(ProfileFields);
        var email = b.Email("email", false);
        var phone = b.String("phone", false, 1, 20, "Телефон до 20 символов", out var phonePresent, out _, allowNull: true);
        var fullName = b.String("fullName", false, 1, 200, "ФИО от 1 до 200 символов");
        if (b.Errors.Count > 0) return ValidationError(b.Errors);

        var target = await Db.Accounts.FirstOrDefaultAsync(a => a.Id == targetId && a.Role == RoleUser);
        if (target is null) return AccountNotFound("Профиль с таким userId и ролью USER не найден");

        if (me.Role == RoleOperator)
        {
            var linked = await Db.Vehicles.AnyAsync(v => v.OperatorId == me.Id && v.OwnerId == targetId);
            if (!linked) return ForbiddenError("За Оператором не закреплено ни одного ТС этого владельца");
        }
        else if (me.Role != RoleAdmin)
        {
            return ForbiddenError("Недостаточно прав");
        }

        if (email is not null && email != target.Email)
        {
            if (await Db.Accounts.AnyAsync(a => a.Email == email && a.Id != targetId))
                return EmailExists();
            target.Email = email;
            target.EmailConfirmed = false; // новый адрес нужно подтвердить заново (п. 2)
        }
        if (phonePresent) target.Phone = phone; // null удаляет номер
        if (fullName is not null) target.FullName = fullName;
        target.UpdatedAt = DateTime.UtcNow;

        try
        {
            await Db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex, out _))
        {
            return EmailExists();
        }

        return Ok(new ApiSuccess<object>(new { id = target.Id }));
    }
}
