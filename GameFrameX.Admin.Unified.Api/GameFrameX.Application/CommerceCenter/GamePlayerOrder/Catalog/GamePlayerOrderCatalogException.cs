namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 权威商品目录发布失败（文档不合法、版本内容冲突）。调用方不得以失败目录继续售卖。
/// </summary>
/// <remarks>
/// Authoritative catalog publishing failed (malformed document or conflicting version content). Callers must not keep selling with a failed catalog.
/// </remarks>
public sealed class GamePlayerOrderCatalogException : Exception
{
    /// <summary>
    /// 以失败原因创建异常。
    /// </summary>
    /// <remarks>
    /// Creates the exception with a failure reason.
    /// </remarks>
    /// <param name="message">失败原因 / Failure reason</param>
    public GamePlayerOrderCatalogException(string message) : base(message)
    {
    }
}
