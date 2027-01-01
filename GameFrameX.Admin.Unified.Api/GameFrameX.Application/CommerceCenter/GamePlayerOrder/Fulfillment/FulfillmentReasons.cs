using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>
/// 账本行失败原因的封闭清单与再投判定（唯一事实来源）。<see cref="GamePlayerOrderFulfillmentEntity.FailureReason"/> 只允许取本清单的稳定码，
/// 游戏服说明只进 <see cref="GamePlayerOrderFulfillmentEntity.ReceiverReceipt"/> 与日志。每个原因码按「请求是否可能已到达游戏服」归入三类：
/// 可重投（请求从未发出）、只核对（结果不明）、不可操作（由退款流程或订单侧处理）。
/// 在真实游戏服的按键幂等与回执查询（FUL-DERIVE-05）验证落地前，结果不明的行一律禁止再投，否则会双发。
/// 后端谓词、账本页按钮可用性、i18n、spec 与 handbook 都从这份清单取值。
/// </summary>
public static class FulfillmentReasons
{
    /// <summary>投递前置门失败：订单缺少已确认的渠道流水。请求从未发往游戏服，可重投。</summary>
    public const string PaymentUnverified = "payment-unverified";

    /// <summary>投递前置门失败：角色或区服无效。请求从未发往游戏服，可重投。</summary>
    public const string TargetInvalid = "target-invalid";

    /// <summary>投递前置门失败：订单内容不是奖励快照。请求从未发往游戏服，可重投。</summary>
    public const string GrantSpecInvalid = "grant-spec-invalid";

    /// <summary>投递前置门失败：订单内容摘要与建单方摘要不一致或缺失，道具标识语义未验证。请求从未发往游戏服，可重投。</summary>
    public const string GrantSpecUnverified = "grant-spec-unverified";

    /// <summary>投递前置门失败：订单未支付。请求从未发往游戏服，可重投。</summary>
    public const string OrderNotPaid = "order-not-paid";

    /// <summary>投递前置门失败：退款扣除时订单已不在已发货状态。请求从未发往游戏服，可重投。</summary>
    public const string RefundStateChanged = "refund-state-changed";

    /// <summary>投递前置门失败：订单商品编号不是规范正整数，无法无损转换为数字游戏服协议的正 long ProductId，意图在占位时即落为待人工，请求从未发往游戏服。可重投（修正订单商品编号后）。</summary>
    public const string InvalidProductId = "invalid-product-id";

    /// <summary>旧版已解锁行，可能已经到账。</summary>
    public const string Rejected = "rejected";

    /// <summary>旧版耗尽行，无法证明每次尝试均未发送。</summary>
    public const string RetryExhausted = "retry-exhausted";

    /// <summary>所有尝试都已证明未发出，等待退避。</summary>
    public const string NotSent = "not-sent";

    /// <summary>仅有未发送记录，自动重试耗尽。</summary>
    public const string NotSentExhausted = "not-sent-exhausted";

    /// <summary>应答丢失、传输失败或回执未终局，结果不明（AwaitingReceipt）。只核对。</summary>
    public const string ReceiptUnconfirmed = "receipt-unconfirmed";

    /// <summary>首次投递后超过核对时限仍未查到回执，结果不明（Review）。只核对。</summary>
    public const string Overdue = "overdue";

    /// <summary>结果不明的行在核对阶段遇到否定回执、旧版重发资格或前置门失败，仍无法确认是否已发放（Review）。只核对。</summary>
    public const string OutcomeUnknown = "outcome-unknown";

    /// <summary>游戏服回执的订单号或意图键与账本行不符（Review）。只核对。</summary>
    public const string ReceiptMismatch = "receipt-mismatch";

    /// <summary>订单已有退款意图，采购行冻结，由退款流程处理。不可操作。</summary>
    public const string RefundFreeze = "refund-freeze";

    /// <summary>账本行对应的订单行不存在，由订单侧处理。不可操作。</summary>
    public const string OrderMissing = "order-missing";

    /// <summary>采购行对应的订单已由其他路径发货，账本行作废（Voided）。</summary>
    public const string OrderAlreadyShipped = "order-already-shipped";

    /// <summary>支付确认时订单币种为空，无法与渠道事实币种核对；订单未被认领，由订单侧补齐币种并经原渠道重发回调或作废。不可操作。</summary>
    public const string CurrencyMissing = "currency-missing";

    /// <summary>待人工（Review）且允许人工补发的原因：投递前置门失败与未发送重试耗尽。</summary>
    public static readonly IReadOnlySet<string> RedeliverableReviewReasons = new HashSet<string>(StringComparer.Ordinal)
    {
        PaymentUnverified, TargetInvalid, GrantSpecInvalid, GrantSpecUnverified, OrderNotPaid, RefundStateChanged, InvalidProductId, NotSentExhausted
    };

    /// <summary>待人工（Review）且结果不明、只允许核对的原因。</summary>
    public static readonly IReadOnlySet<string> ReconcileOnlyReviewReasons = new HashSet<string>(StringComparer.Ordinal)
    {
        Overdue, OutcomeUnknown, ReceiptMismatch, Rejected, RetryExhausted
    };

    /// <summary>待人工（Review）且不可人工操作的原因。</summary>
    public static readonly IReadOnlySet<string> BlockedReviewReasons = new HashSet<string>(StringComparer.Ordinal)
    {
        RefundFreeze, OrderMissing, CurrencyMissing
    };

    /// <summary>账本行对人工动作的分类。</summary>
    public enum Disposition
    {
        /// <summary>已入账或已作废，人工动作幂等回放。</summary>
        Settled,

        /// <summary>可重投：请求从未发出。</summary>
        Redeliverable,

        /// <summary>结果不明：请求可能已到达游戏服，只能核对回执，禁止再投。</summary>
        ReconcileOnly,

        /// <summary>不可操作：由退款流程或订单侧处理。</summary>
        Blocked
    }

    /// <summary>
    /// 再投判定。只看账本事实：待核对与投递中一律只核对；待人工按原因码归类，未登记的原因按只核对处理（宁可少发不可双发）；
    /// 只认可从未发送的尝试链。旧版否定解锁历史不得因升级、重启或时钟推进恢复投递资格。
    /// </summary>
    public static Disposition Classify(GamePlayerOrderFulfillmentEntity ledger)
    {
        switch (ledger.Status)
        {
            case GamePlayerOrderFulfillmentStatusEnum.Success:
            case GamePlayerOrderFulfillmentStatusEnum.Voided:
                return Disposition.Settled;
            case GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt:
            case GamePlayerOrderFulfillmentStatusEnum.InFlight:
                return Disposition.ReconcileOnly;
            case GamePlayerOrderFulfillmentStatusEnum.Pending:
                return HasOnlyUnsentAttempts(ledger) && ledger.FailureReason is not (Rejected or RetryExhausted)
                    ? Disposition.Redeliverable
                    : Disposition.ReconcileOnly;
            default:
                var reason = ledger.FailureReason ?? string.Empty;
                if (RedeliverableReviewReasons.Contains(reason) && HasOnlyUnsentAttempts(ledger))
                {
                    return Disposition.Redeliverable;
                }

                return BlockedReviewReasons.Contains(reason) ? Disposition.Blocked : Disposition.ReconcileOnly;
        }
    }

    // 未发送标记只能由本端发送前失败写入。旧行即使被人工复位过也不能依靠空原因重新取得资格。
    private static bool HasOnlyUnsentAttempts(GamePlayerOrderFulfillmentEntity ledger)
    {
        return ledger.ConsumedNegativeReceipts == null &&
               (ledger.AttemptCount == 0 || ledger.FailureReason is NotSent or NotSentExhausted);
    }
}