using System.Diagnostics;
using GameFrameX.Foundation.Logger;

namespace GameFrameX.Core.Logging;

/// <summary>仅在登录请求内串联各层诊断。只传入允许公开的字段，不记录凭据、异常原文或完整请求地址。</summary>
public sealed class GameLoginTrace : IDisposable
{
    private static readonly AsyncLocal<GameLoginTrace?> Active = new();
    private readonly GameLoginTrace? previous = Active.Value;
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private readonly string prefix;
    private long started;
    private int sequence;
    private string stage = "登录入口";

    public GameLoginTrace(string traceIdentifier, long packageId)
    {
        prefix = $"[GameAccount.Login] TraceIdentifier={traceIdentifier} PackageId={packageId}";
        Active.Value = this;
    }

    public static GameLoginTrace? Current => Active.Value;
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
        var line = $"{prefix} #{++sequence} 总耗时={milliseconds}ms 阶段={stage} 阶段耗时={milliseconds - started}ms {details}";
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
