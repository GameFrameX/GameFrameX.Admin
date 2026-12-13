namespace GameFrameX.Application.GmCenter.Console.Dto;

/// <summary>
/// 统一审计检索分页响应（Admin 出参；change C344 / vault:C9 S8.2）。
/// </summary>
public class PageOnlineAuditSearchResponse
{
    /// <summary>
    /// 统一审计行（三来源归并，按 OccurredAt 倒序）。
    /// </summary>
    public List<OnlineAuditSearchEntryResponse> Items { get; set; } = new List<OnlineAuditSearchEntryResponse>();

    /// <summary>
    /// 下一页游标。同秒尚有记录时包含来源和稳定行键，跨秒边界兼容纯秒格式；空值表示已读尽。
    /// </summary>
    public string? NextCursor { get; set; }

    /// <summary>
    /// 是否还有更多（任一来源仍有剩余即为 true）。
    /// </summary>
    public bool HasMore { get; set; }
}
