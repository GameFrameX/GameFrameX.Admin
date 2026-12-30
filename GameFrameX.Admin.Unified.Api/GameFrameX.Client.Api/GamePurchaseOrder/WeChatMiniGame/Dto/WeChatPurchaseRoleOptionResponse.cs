namespace GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame.Dto;

/// <summary>当前微信玩家在已启用区服可选择的角色及其订单目录版本。</summary>
public sealed class WeChatPurchaseRoleOptionResponse
{
    /// <summary>角色白名单标记，仅供展示。</summary>
    public bool? IsSandbox { get; set; }
    /// <summary>角色主键。</summary>
    public string PlayerId { get; set; } = "";
    /// <summary>区服主键。</summary>
    public string AreaId { get; set; } = "";
    /// <summary>该区生效的目录版本。</summary>
    public string CatalogVersion { get; set; } = "";
}
