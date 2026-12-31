namespace GameFrameX.Core.Service.Application;

/// <summary>后台任务的持久化参数，仅在当前异步流内传递；上下文本身不代替执行前的实时授权。</summary>
/// <param name="ApplicationId">任务实际归属的应用，禁止默认应用。</param>
/// <param name="UserId">持久化的发起账号，执行时重新验证其状态与应用内动作权限。</param>
/// <param name="MailId">待投递邮件，非邮件任务为零。</param>
public sealed record ApplicationExecutionContext(long ApplicationId, long UserId, long MailId)
{
    /// <summary>调度器取出的任务主键与版本，投递前重新核对。</summary>
    public long? JobId { get; init; }

    /// <summary>本次排队的持久化指令版本。</summary>
    public long? InstructionVersion { get; init; }

    private static readonly AsyncLocal<ApplicationExecutionContext?> Slot = new();

    /// <summary>当前异步任务声明的持久化参数；未进入作用域时为空。</summary>
    public static ApplicationExecutionContext? Current => Slot.Value;

    /// <summary>为当前异步执行建立上下文，释放时恢复外层上下文。</summary>
    /// <returns>恢复外层上下文的作用域，必须释放。</returns>
    public IDisposable Enter()
    {
        var previous = Slot.Value;
        Slot.Value = this;
        return new Scope(previous);
    }

    private sealed class Scope : IDisposable
    {
        private readonly ApplicationExecutionContext? previous;

        public Scope(ApplicationExecutionContext? previous)
        {
            this.previous = previous;
        }

        public void Dispose()
        {
            Slot.Value = previous;
        }
    }
}