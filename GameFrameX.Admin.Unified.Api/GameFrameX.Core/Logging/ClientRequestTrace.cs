using System.Diagnostics;
using GameFrameX.Foundation.Logger;

namespace GameFrameX.Core.Logging;

/// <summary>在 Client.Api 请求内串联各层诊断。只传入允许公开的字段，不记录凭据、异常原文或完整请求地址。</summary>
public sealed class ClientRequestTrace : IDisposable
{
    private static readonly AsyncLocal<ClientRequestTrace?> Active = new();
    private readonly ClientRequestTrace? previous = Active.Value;
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private readonly string prefix;
    private long started;
    private int sequence;
    private string stage = "请求入口";

    public ClientRequestTrace(string traceIdentifier, string operation)
    {
        prefix = $"[{operation}] TraceIdentifier={traceIdentifier}";
        Active.Value = this;
    }

    public static ClientRequestTrace? Current => Active.Value;
    public string Stage => stage;

    public void Step(string next, string details = "")
    {
        Write($"结束={stage} 开始={next} {details}");
        stage = next;
        started = elapsed.ElapsedMilliseconds;
    }

    public void Write(string details)
    {
        var milliseconds = elapsed.ElapsedMilliseconds;
        var line = $"{prefix} #{Interlocked.Increment(ref sequence)} 总耗时={milliseconds}ms 阶段={stage} 阶段耗时={milliseconds - started}ms {details}";
        LogHelper.InfoConsole(line.ReplaceLineEndings(" "));
    }

    public void Failure(Exception exception)
    {
        var cause = exception.GetBaseException();
        var location = new StackTrace(cause, true).GetFrame(0);
        var method = location?.GetMethod();
        var state = cause is Npgsql.PostgresException databaseFailure ? databaseFailure.SqlState : null;
        var network = exception is HttpRequestException requestFailure ? requestFailure.HttpRequestError.ToString() : null;
        Write($"失败={exception.GetType().Name} 根因类型={cause.GetType().Name} 网络错误={network} SQLSTATE={state} 位置={method?.DeclaringType?.FullName}.{method?.Name} 行={location?.GetFileLineNumber()}");
    }

    public void Dispose()
    {
        Active.Value = previous;
    }
}
