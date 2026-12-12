using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>运营父链远程操作的持久化占位。未完成表示结果待核对，禁止自动重试；保留请求快照用于人工对账。</summary>
[SugarTable(null, "运营父链远程操作")]
[BusinessTable]
[SugarIndex("ix_operations_parent_mutation_target", nameof(ApplicationId), OrderByType.Asc, nameof(TargetId), OrderByType.Asc)]
[IncrementTable]
public sealed class OperationsParentMutationEntity : EntityBasic
{
    /// <summary>短事务内通过父链确认的应用。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }

    /// <summary>实际授权动作路由。</summary>
    [SugarColumn(Length = EntityStringLength.Length256)]
    public string Route { get; set; } = string.Empty;

    /// <summary>持久化原目标主键。</summary>
    [SugarColumn(DefaultValue = "0")]
    public long TargetId { get; set; }

    /// <summary>已校验的目标、区服与请求快照，不含连接凭据。</summary>
    [SugarColumn(ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string SnapshotJson { get; set; } = string.Empty;

    /// <summary>仅在收到明确成功回执且本地状态提交成功后置真。</summary>
    [SugarColumn(DefaultValue = "false")]
    public bool Completed { get; set; }
}
