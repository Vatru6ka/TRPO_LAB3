namespace autotrek.Models;

public record ApiSuccess<T>(T Data);

public record ErrorDetail(string Field, string Message);
public record ApiErrorBody(string Code, string Message, List<ErrorDetail>? Details = null);
public record ApiErrorResponse(ApiErrorBody Error);

public record RegisterRequest(string? Email, string? Password, string? FullName);
public record ConfirmEmailRequest(string? Email);
public record LoginRequest(string? Email, string? Password);
public record PasswordResetRequest(string? Email, string? NewPassword);