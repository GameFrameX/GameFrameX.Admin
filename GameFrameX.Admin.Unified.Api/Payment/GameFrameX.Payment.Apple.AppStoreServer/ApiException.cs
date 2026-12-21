namespace GameFrameX.Payment.Apple.AppStoreServer;

/// <summary>
/// App Store Server API 异常类：封装与 App Store Server API 交互时由非成功状态码产生的错误信息。
/// </summary>
/// <remarks>
/// App Store Server API exception: wraps the error information produced by an unsuccessful status code when interacting with the App Store Server API.
/// </remarks>
public sealed class ApiException : Exception
{
    /// <summary>
    /// HTTP 响应状态码
    /// </summary>
    /// <remarks>
    /// Gets the HTTP response status code.
    /// </remarks>
    /// <value>HTTP 响应状态码 / HTTP response status code</value>
    public int HttpStatusCode { get; }

    /// <summary>
    /// Apple 返回的错误码；未从响应体解析到时为 null
    /// </summary>
    /// <remarks>
    /// Gets the error code returned by Apple; <c>null</c> when it is not parsed from the response body.
    /// </remarks>
    /// <value>Apple 错误码；未解析到时为 null / The Apple error code; <c>null</c> when not parsed</value>
    public int? ApiError { get; }

    /// <summary>
    /// 错误描述信息；未从响应体解析到 errorMessage 时为 null
    /// </summary>
    /// <remarks>
    /// Gets the error message; <c>null</c> when errorMessage is not parsed from the response body.
    /// </remarks>
    /// <value>错误描述信息；未解析到时为 null / The error message; <c>null</c> when not parsed</value>
    public string? ErrorMessage { get; }

    /// <summary>
    /// 初始化 ApiException 实例。
    /// </summary>
    /// <remarks>
    /// Initializes an ApiException instance. When <paramref name="errorMessage"/> is <c>null</c>, the exception message falls back to the HTTP status code, followed by the API error code when present.
    /// </remarks>
    /// <param name="httpStatusCode">HTTP 状态码 / HTTP status code</param>
    /// <param name="apiError">Apple 错误码，可选 / Apple error code, optional</param>
    /// <param name="errorMessage">错误描述信息，可选；为 null 时异常消息回退为状态码（及错误码） / Error message, optional; when <c>null</c>, the exception message falls back to the status code (and error code)</param>
    public ApiException(int httpStatusCode, int? apiError = null, string? errorMessage = null) : base(errorMessage ?? $"HTTP {httpStatusCode}" + (apiError.HasValue ? $", API Error: {apiError}" : ""))
    {
        HttpStatusCode = httpStatusCode;
        ApiError = apiError;
        ErrorMessage = errorMessage;
    }
}