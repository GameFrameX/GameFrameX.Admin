using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

[BusinessTable]
[SugarIndex("ux_purchase_nonce_digest", nameof(Digest), OrderByType.Asc, true)]
[SugarIndex("idx_purchase_nonce_expiry", nameof(ExpiresAt), OrderByType.Asc)]
public sealed class GamePurchaseSignatureNonceEntity : EntityBasic
{
    [SugarColumn(Length = EntityStringLength.Length256)] public string Digest { get; set; } = string.Empty;
    public long ExpiresAt { get; set; }
}
