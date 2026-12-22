using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 玩家直连订单契约的协议开关：按应用（区服为 0）或应用加区服发布，决定该作用域是否开放新契约、绑定的目录版本、环境与允许渠道。
/// </summary>
/// <remarks>
/// Protocol switch for the player-direct purchase order contract. Published per application (area 0) or per application and area,
/// deciding whether the contract is enabled for that scope, the bound catalog version, the environment and the allowed channels.
/// </remarks>
[SugarTable(null, "玩家直连订单协议策略")]
[BusinessTable]
[SugarIndex("ux_game_purchase_order_policy_scope", nameof(ApplicationId), OrderByType.Asc, nameof(AreaId), OrderByType.Asc, true)]
public sealed class GamePurchaseOrderPolicyEntity : EntityBasic
{
    /// <summary>
    /// 策略所属应用。
    /// </summary>
    /// <remarks>
    /// Application that owns the policy.
    /// </remarks>
    [SugarColumn(ColumnDescription = "应用Id", DefaultValue = "0")]
    public long ApplicationId { get; set; }

    /// <summary>
    /// 生效区服；0 表示应用默认策略，区服级策略优先。
    /// </summary>
    /// <remarks>
    /// Effective area; 0 denotes the application default policy and an area-level policy takes precedence.
    /// </remarks>
    [SugarColumn(ColumnDescription = "区服Id", DefaultValue = "0")]
    public long AreaId { get; set; }

    /// <summary>
    /// 是否开放新契约；关闭只停新意图，既有订单仍可查询与分页恢复。
    /// </summary>
    /// <remarks>
    /// Whether the new contract is open; disabling only stops new intents while existing orders stay queryable and recoverable.
    /// </remarks>
    [SugarColumn(ColumnDescription = "是否启用", DefaultValue = "false")]
    public bool IsContractEnabled { get; set; }

    /// <summary>
    /// 服务端判定的交易环境（release 或 sandbox），写入订单且与客户端会话环境一致性核对。
    /// </summary>
    /// <remarks>
    /// Server-decided trade environment (release or sandbox), written to orders and checked for consistency with the client session.
    /// </remarks>
    [SugarColumn(ColumnDescription = "交易环境", Length = EntityStringLength.Length256)]
    public string Environment { get; set; } = null!;

    /// <summary>
    /// 该作用域当前生效的目录版本；建单请求携带的版本必须逐字一致。
    /// </summary>
    /// <remarks>
    /// Catalog version currently effective for this scope; the version carried by a create request must match verbatim.
    /// </remarks>
    [SugarColumn(ColumnDescription = "生效目录版本", Length = EntityStringLength.Length256)]
    public string CatalogVersion { get; set; } = null!;

    /// <summary>
    /// 允许建单的支付渠道，逗号分隔；目录条目与策略同时允许才可售。
    /// </summary>
    /// <remarks>
    /// Payment channels allowed to create orders, comma separated; an item is sellable only when both the catalog item and the policy allow it.
    /// </remarks>
    [SugarColumn(ColumnDescription = "允许渠道", Length = EntityStringLength.Length256)]
    public string AllowedChannels { get; set; } = null!;

    /// <summary>
    /// 订单可支付时长（秒），超过后建单回放不再返回支付载荷。
    /// </summary>
    /// <remarks>
    /// Payable window of an order in seconds; after it elapses, create replays no longer return a payment payload.
    /// </remarks>
    [SugarColumn(ColumnDescription = "可支付秒数", DefaultValue = "1800")]
    public int OrderPayableSeconds { get; set; } = 1800;
    
    /// <summary>运营在当前策略发布的常规战令售卖期，左右边界为 UTC 秒，结束时刻不含在内。</summary>
    [SugarColumn(IsNullable = true, Length = EntityStringLength.Length256)]
    public string? BattlePassSeason { get; set; }
    [SugarColumn(IsNullable = true)]
    public long? SeasonStartAt { get; set; }
    [SugarColumn(IsNullable = true)]
    public long? SeasonEndAt { get; set; }

}
