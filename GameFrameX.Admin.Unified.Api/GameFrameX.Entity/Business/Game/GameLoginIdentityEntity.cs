using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>仅记录已验证的渠道身份摘要。应用、分包和渠道均参与摘要，停用记录继续占位。</summary>
[BusinessTable]
[SugarTable(null, "游戏登录身份")]
[SugarIndex("ux_game_login_subject", nameof(SubjectDigest), OrderByType.Asc, true)]
public sealed class GameLoginIdentityEntity : EntityBasic
{
    public long ApplicationId { get; set; }
    public long PackageId { get; set; }
    public long UserId { get; set; }
    [SugarColumn(Length = 64)] public string SubjectDigest { get; set; } = string.Empty;
    [SugarColumn(Length = 64)] public string PayerDigest { get; set; } = string.Empty;
}
