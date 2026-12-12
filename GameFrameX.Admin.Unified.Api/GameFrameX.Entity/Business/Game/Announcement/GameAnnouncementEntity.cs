using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game.Announcement;

/// <summary>
/// 游戏内公告
/// </summary>
[SugarTable(null, "游戏内公告")]
[BusinessTable]
[IncrementTable]
public class GameAnnouncementEntity : EntityBasic
{
    /// <summary>业务所属应用，全服仅表示本应用全部区服。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }


    /// <summary>
    /// 语言。default 表示兜底公告。
    /// </summary>
    [SugarColumn(ColumnDescription = "语言", Length = EntityStringLength.Length256, IsNullable = true)]
    public string Language { get; set; } = "default";

    /// <summary>
    /// 区服ID
    /// </summary>
    [SugarColumn(ColumnDescription = "区服ID")]
    public long? AreaId { get; set; }

    /// <summary>
    /// 标题
    /// </summary>
    [SugarColumn(ColumnDescription = "标题", Length = EntityStringLength.Length512)]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 标题本地化Key
    /// </summary>
    [SugarColumn(ColumnDescription = "标题本地化Key", Length = EntityStringLength.Length512)]
    public string TitleLocalizationKey { get; set; } = string.Empty;

    /// <summary>
    /// 内容
    /// </summary>
    [SugarColumn(ColumnDescription = "内容", ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// 内容本地化Key
    /// </summary>
    [SugarColumn(ColumnDescription = "内容本地化Key", Length = EntityStringLength.Length512)]
    public string ContentLocalizationKey { get; set; } = string.Empty;

    /// <summary>
    /// 公告开始显示的时间。
    /// </summary>
    [SugarColumn(ColumnDescription = "开始时间", DefaultValue = "0")]
    public long StartTime { get; set; }

    /// <summary>
    /// 公告结束显示的时间。
    /// </summary>
    [SugarColumn(ColumnDescription = "结束时间", DefaultValue = "0")]
    public long EndTime { get; set; }

    /// <summary>
    /// 用于确定公告的显示优先级。
    /// </summary>
    [SugarColumn(ColumnDescription = "优先级", DefaultValue = "0")]
    public int Priority { get; set; }

    /// <summary>
    /// 指示公告当前是否应该被激活或显示。
    /// </summary>
    [SugarColumn(ColumnDescription = "是否激活", DefaultValue = "false")]
    public bool IsActive { get; set; }
}