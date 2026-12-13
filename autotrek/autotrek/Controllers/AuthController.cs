using System.Text.RegularExpressions;
using autotrek.Data;
using autotrek.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace autotrek.Controllers;

[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    public AuthController(AppDbContext db) => _db = db;

    /// <summary>1. Регистрация нового пользователя.</summary>
    [HttpPost("register")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest? req)
    {
        var details = new List<ErrorDetail>();
        var email = req?.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        var password = req?.Password ?? string.Empty;
        var fullName = req?.FullName?.Trim() ?? string.Empty;

        if (string.IsNullOrEmpty(email) || email.Length > 320 || !Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
            details.Add(new ErrorDetail("email", "Некорректный формат email"));

        if (password.Length < 8 || password.Length > 128 || !password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            details.Add(new ErrorDetail("password", "Пароль от 8 до 128 символов, минимум одна буква и одна цифра"));

        if (fullName.Length < 1 || fullName.Length > 200)
            details.Add(new ErrorDetail("fullName", "ФИО должно содержать от 1 до 200 символов"));

        if (details.Count > 0)
            return BadRequest(new ApiErrorResponse(new ApiErrorBody("VALIDATION_ERROR", "Переданные данные не прошли проверку", details)));

        if (await _db.Accounts.AnyAsync(a => a.Email == email))
            return Conflict(new ApiErrorResponse(new ApiErrorBody("EMAIL_ALREADY_EXISTS", "Такой email уже зарегистрирован")));

        var account = new Account
        {
            Id = Guid.NewGuid(),
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password, 10),
            FullName = fullName,
            Role = "USER",
            EmailConfirmed = false,
            IsLoggedIn = false,
            IsBlocked = false,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _db.Accounts.Add(account);
        await _db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, new ApiSuccess<object>(new
        {
            accountId = account.Id,
            email = account.Email
        }));
    }

    /// <summary>2. Подтверждение email.</summary>
    [HttpPost("confirm-email")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmEmail([FromBody] ConfirmEmailRequest? req)
    {
        var email = req?.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrEmpty(email) || !Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
        {
            return BadRequest(new ApiErrorResponse(new ApiErrorBody(
                "VALIDATION_ERROR", "Переданные данные не прошли проверку",
                new List<ErrorDetail> { new("email", "Некорректный формат email") })));
        }

        var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.Email == email);
        if (acc is null)
            return NotFound(new ApiErrorResponse(new ApiErrorBody("ACCOUNT_NOT_FOUND", "Учётной записи с таким email нет")));

        if (acc.EmailConfirmed)
            return Conflict(new ApiErrorResponse(new ApiErrorBody("EMAIL_ALREADY_CONFIRMED", "Email уже был подтверждён")));

        acc.EmailConfirmed = true;
        acc.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(new ApiSuccess<object>(new { emailConfirmed = true }));
    }

    /// <summary>3. Авторизация.</summary>
    [HttpPost("login")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Login([FromBody] LoginRequest? req)
    {
        var email = req?.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        var password = req?.Password ?? string.Empty;

        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            return BadRequest(new ApiErrorResponse(new ApiErrorBody("VALIDATION_ERROR", "Необходимо указать email и пароль")));

        var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.Email == email);
        if (acc is null || !BCrypt.Net.BCrypt.Verify(password, acc.PasswordHash))
            return Unauthorized(new ApiErrorResponse(new ApiErrorBody("INVALID_CREDENTIALS", "Email или пароль неверны")));

        if (!acc.EmailConfirmed)
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(new ApiErrorBody("EMAIL_NOT_CONFIRMED", "Email ещё не подтверждён")));

        if (acc.IsBlocked)
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(new ApiErrorBody("ACCOUNT_BLOCKED", "Учётная запись заблокирована")));

        acc.IsLoggedIn = true;
        acc.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(new ApiSuccess<object>(new
        {
            id = acc.Id,
            email = acc.Email,
            fullName = acc.FullName,
            role = acc.Role
        }));
    }

    /// <summary>4. Восстановление пароля.</summary>
    [HttpPost("password-reset")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> PasswordReset([FromBody] PasswordResetRequest? req)
    {
        var email = req?.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        var newPassword = req?.NewPassword ?? string.Empty;

        if (string.IsNullOrEmpty(email) || newPassword.Length < 8 || newPassword.Length > 128 ||
            !newPassword.Any(char.IsLetter) || !newPassword.Any(char.IsDigit))
        {
            return BadRequest(new ApiErrorResponse(new ApiErrorBody("VALIDATION_ERROR", "Переданные данные не прошли проверку")));
        }

        var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.Email == email);
        if (acc is null)
            return NotFound(new ApiErrorResponse(new ApiErrorBody("ACCOUNT_NOT_FOUND", "Учётной записи нет")));

        if (!acc.EmailConfirmed)
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(new ApiErrorBody("EMAIL_NOT_CONFIRMED", "Email учётки не подтверждён")));

        acc.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword, 10);
        acc.IsLoggedIn = false;
        acc.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(new ApiSuccess<object>(new { passwordChanged = true }));
    }

    /// <summary>5. Выход из учётной записи.</summary>
    [HttpPost("logout")]
    [ProducesResponseType(typeof(ApiSuccess<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout([FromHeader(Name = "X-User-Id")] Guid? userId)
    {
        if (userId is null)
            return Unauthorized(new ApiErrorResponse(new ApiErrorBody("UNAUTHORIZED", "Нет заголовка X-User-Id")));

        var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.Id == userId.Value);
        if (acc is null || !acc.IsLoggedIn)
            return Unauthorized(new ApiErrorResponse(new ApiErrorBody("UNAUTHORIZED", "Учётная запись не найдена или вход не выполнен")));

        acc.IsLoggedIn = false;
        acc.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(new ApiSuccess<object>(new { loggedOut = true }));
    }
}