using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 邮件模板分类
/// </summary>
[SugarTable(null, "邮件模板分类")]
[BusinessTable]
[IncrementTable]
public class GameMailTemplateCategoryEntity : EntityBasicSelect
{
    /// <summary>业务所属应用，必须由可信应用上下文写入。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }


    /// <summary>
    /// 图标
    /// </summary>
    [SugarColumn(ColumnDescription = "图标", Length = EntityStringLength.Length512, IsNullable = true)]
    public string Icon { get; set; } = null!;

    /// <summary>
    /// 排序
    /// </summary>
    [SugarColumn(ColumnDescription = "排序", DefaultValue = "0")]
    public int Sort { get; set; }
}