// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Abstract.Interface;

/// <summary>
/// 玩家订单基础契约：支付渠道下单与验票通用的订单字段。
/// </summary>
/// <remarks>
/// Base game order contract: the order fields shared by payment channel order creation and receipt verification.
/// </remarks>
public interface IGamePlayerOrderBase
{
    /// <summary>
    /// 订单主键。必须设置，唯一标识一个订单。
    /// </summary>
    /// <remarks>
    /// Gets or sets the order primary key. It must be set and uniquely identifies an order.
    /// </remarks>
    /// <value>订单主键 / Order primary key</value>
    long Id { get; set; }

    /// <summary>
    /// 角色ID。必须设置，表示下单用户的角色标识。
    /// </summary>
    /// <remarks>
    /// Gets or sets the player ID. It must be set and identifies the player that placed the order.
    /// </remarks>
    /// <value>角色 ID / Player ID</value>
    string PlayerId { get; set; }

    /// <summary>
    /// 账号ID。必须设置，表示下单用户的账号标识。
    /// </summary>
    /// <remarks>
    /// Gets or sets the account ID. It must be set and identifies the account that placed the order.
    /// </remarks>
    /// <value>账号 ID / Account ID</value>
    string AccountId { get; set; }

    /// <summary>
    /// 区服ID。必须设置，表示下单用户所在的区服标识。
    /// </summary>
    /// <remarks>
    /// Gets or sets the area ID. It must be set and identifies the server area of the user who placed the order.
    /// </remarks>
    /// <value>区服 ID / Area ID</value>
    string AreaId { get; set; }

    /// <summary>
    /// 商品编号（业务唯一编号）
    /// </summary>
    /// <remarks>
    /// Gets or sets the product id (the business-unique product identifier).
    /// </remarks>
    /// <value>商品编号 / Product id</value>
    string ProductId { get; set; }

    /// <summary>
    /// 订单号（字符串形式的订单标识，区别于数值主键 <see cref="Id"/>）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the order number, the string identifier of the order as distinct from the numeric primary key <see cref="Id"/>.
    /// </remarks>
    /// <value>订单号 / Order number</value>
    string OrderId { get; set; }

    /// <summary>
    /// 货币类型。必须设置，表示下单使用的货币类型，如CNY、USD等。
    /// </summary>
    /// <remarks>
    /// Gets or sets the currency type. It must be set and is the currency used for the order, such as CNY or USD.
    /// </remarks>
    /// <value>货币类型 / Currency type</value>
    string Country { get; set; }

    /// <summary>
    /// 客户端IP地址。必须设置，表示下单用户的客户端IP地址。
    /// </summary>
    /// <remarks>
    /// Gets or sets the client IP address. It must be set and is the IP address of the client that placed the order.
    /// </remarks>
    /// <value>客户端 IP 地址 / Client IP address</value>
    string ClientIp { get; set; }

    /// <summary>
    /// 是否为沙盒用户
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the user is a sandbox user.
    /// </remarks>
    /// <value>是否为沙盒用户 / Whether the user is a sandbox user</value>
    bool IsSandbox { get; set; }

    /// <summary>
    /// 真实价格（最小货币单位的整数，如人民币分）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the actual price in integer minor currency units, such as fen for CNY.
    /// </remarks>
    /// <value>真实价格 / Actual price</value>
    public long Amount { get; set; }
}