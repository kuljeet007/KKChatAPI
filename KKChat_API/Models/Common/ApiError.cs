namespace KKChat_API.Models.Common;

/// <summary>
/// Structured API error descriptor mapped to RFC 9457 ProblemDetails responses.
/// </summary>
public sealed record ApiError(string Code, string Message, ErrorKind Kind = ErrorKind.BadRequest)
{
    public static ApiError BadRequest(string code, string message) => new(code, message, ErrorKind.BadRequest);
    public static ApiError Unauthorized(string code, string message) => new(code, message, ErrorKind.Unauthorized);
    public static ApiError Forbidden(string code, string message) => new(code, message, ErrorKind.Forbidden);
    public static ApiError NotFound(string code, string message) => new(code, message, ErrorKind.NotFound);
    public static ApiError Conflict(string code, string message) => new(code, message, ErrorKind.Conflict);
    public static ApiError TooManyRequests(string code, string message) => new(code, message, ErrorKind.TooManyRequests);
    public static ApiError Internal(string code, string message) => new(code, message, ErrorKind.Internal);
}

public enum ErrorKind
{
    BadRequest = 400,
    Unauthorized = 401,
    Forbidden = 403,
    NotFound = 404,
    Conflict = 409,
    TooManyRequests = 429,
    Internal = 500
}
