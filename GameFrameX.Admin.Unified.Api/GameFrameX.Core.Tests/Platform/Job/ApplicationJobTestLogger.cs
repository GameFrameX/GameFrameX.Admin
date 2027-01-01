using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace GameFrameX.Core.Tests.Platform.Job;

/// <summary>保存派发器捕获的异常，使正向作业失败能输出真实根因。</summary>
internal sealed class ApplicationJobTestLogger<T> : ILogger<T>
{
    internal ConcurrentQueue<Exception> Errors { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull
    {
        return null;
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (exception != null)
        {
            Errors.Enqueue(exception);
        }
    }
}