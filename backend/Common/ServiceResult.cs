namespace SelcukSDS.Api.Common;

public enum ServiceErrorType
{
    Validation,
    NotFound,
    Conflict,
    Unauthorized,
    Forbidden,
    Upstream
}

/// <summary>Servis katmanından HTTP'den bağımsız başarı/hata sonucu.</summary>
public sealed class ServiceResult<T>
{
    private ServiceResult(T? value, ServiceErrorType? errorType, string? error, string? code)
    {
        Value = value;
        ErrorType = errorType;
        Error = error;
        Code = code;
    }

    public T? Value { get; }
    public ServiceErrorType? ErrorType { get; }
    public string? Error { get; }
    public string? Code { get; }
    public bool IsSuccess => ErrorType is null;

    public static ServiceResult<T> Ok(T value) => new(value, null, null, null);

    public static ServiceResult<T> Fail(ServiceErrorType type, string message, string? code = null) => new(default, type, message, code);
}
