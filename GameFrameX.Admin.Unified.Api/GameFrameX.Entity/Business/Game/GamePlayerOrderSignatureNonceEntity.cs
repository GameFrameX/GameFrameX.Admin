using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

[SugarTable(null, "直连签名防重放记录")]
[SugarIndex("ux_purchase_nonce_digest", nameof(Digest), OrderByType.Asc, true)]
[SugarIndex("idx_purchase_nonce_expiry", nameof(ExpiresAt), OrderByType.Asc)]
public sealed class GamePlayerOrderSignatureNonceEntity : EntityBasic
{
    [SugarColumn(Length = EntityStringLength.Length256)]
    public string Digest { get; set; } = string.Empty;

    [SugarColumn(DefaultValue = "0")] public long ExpiresAt { get; set; }
}