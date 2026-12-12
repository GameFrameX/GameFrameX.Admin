using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Entity.Business.Game.Announcement;

namespace GameFrameX.Client.Api.GameAnnouncement.Dto;

/// <summary>
/// 游戏公告输出参数，显式保留客户端字段，避免持久化归属字段进入响应。
/// </summary>
/// <remarks>Preserves the published announcement fields independently of persistence ownership.</remarks>
public class GameAnnouncementResponse : EntityBaseId, IBasePageResponse<GameAnnouncementEntity>
{
    /// <summary>公告语言。</summary>
    public string Language { get; set; } = "default";

    /// <summary>区服标识；空值表示全服公告。</summary>
    public long? AreaId { get; set; }

    /// <summary>公告标题。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>标题本地化键。</summary>
    public string TitleLocalizationKey { get; set; } = string.Empty;

    /// <summary>公告内容。</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>内容本地化键。</summary>
    public string ContentLocalizationKey { get; set; } = string.Empty;

    /// <summary>开始显示时间。</summary>
    public long StartTime { get; set; }

    /// <summary>结束显示时间。</summary>
    public long EndTime { get; set; }

    /// <summary>显示优先级。</summary>
    public int Priority { get; set; }

    /// <summary>是否激活。</summary>
    public bool IsActive { get; set; }

    /// <summary>创建人标识。</summary>
    public long? CreatedId { get; set; }

    /// <summary>创建时间。</summary>
    public long CreatedTime { get; set; }

    /// <summary>创建人姓名。</summary>
    public string? CreatedName { get; set; }

    /// <summary>更新次数。</summary>
    public int? UpdateCount { get; set; }

    /// <summary>更新时间。</summary>
    public long? UpdateTime { get; set; }

    /// <summary>更新人标识。</summary>
    public long? UpdatedId { get; set; }

    /// <summary>更新人姓名。</summary>
    public string? UpdatedName { get; set; }

    /// <summary>软删除标记。</summary>
    public bool? IsDeleted { get; set; } = false;

    /// <summary>删除时间。</summary>
    public long? DeleteTime { get; set; }

    /// <summary>删除人标识。</summary>
    public long? DeletedId { get; set; }

    /// <summary>删除人姓名。</summary>
    public string? DeletedName { get; set; }

    /// <summary>行版本号。</summary>
    public long? RowVersion { get; set; } = 0;

    /// <summary>是否启用。</summary>
    public bool? IsEnabled { get; set; }
}