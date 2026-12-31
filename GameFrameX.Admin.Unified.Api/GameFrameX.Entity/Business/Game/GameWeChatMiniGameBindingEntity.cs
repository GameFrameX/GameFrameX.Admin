using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>经微信服务端和独立账号凭证同时证明的绑定。历史自报微信号不能建立或替代此记录。</summary>
[SugarTable(null, "购买微信双向验证绑定")]
[SugarIndex("ux_purchase_wechat_payer", nameof(ApplicationId), OrderByType.Asc, nameof(PayerDigest), OrderByType.Asc, true)]
[SugarIndex("ux_purchase_wechat_owner", nameof(ApplicationId), OrderByType.Asc, nameof(WeChatApplicationId), OrderByType.Asc, nameof(UserId), OrderByType.Asc, true)]
public sealed class GameWeChatMiniGameBindingEntity : EntityBasic
{
    [SugarColumn(IsNullable = false)] public long ApplicationId { get; set; }
    [SugarColumn(IsNullable = false)] public long UserId { get; set; }
    [SugarColumn(ColumnName = "we_chat_app_id", Length = EntityStringLength.Length256)] public string WeChatApplicationId { get; set; } = string.Empty; // c406-keep（C424 D10 微信小游戏绑定表 we_chat_app_id 物理列名，历史协议键）
    [SugarColumn(Length = EntityStringLength.Length256)] public string PayerDigest { get; set; } = string.Empty;
    [SugarColumn(Length = EntityStringLength.Length256)] public string VerificationSource { get; set; } = string.Empty;
}
