using GameFrameX.Entity.System;

namespace GameFrameX.Entity.Business;

/// <summary>
/// 主库共享的渠道定义表。
/// 分包、支付与兑换码等业务通过渠道标识引用此字典。
/// </summary>
[SugarTable(null, "业务渠道定义表")]
[BusinessTable]
[IncrementTable]
public class ChannelDefinitionEntity : ChannelDefinition
{
    /// <summary>业务所属应用；平台公共渠道仍由独立全局表承载。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }

}