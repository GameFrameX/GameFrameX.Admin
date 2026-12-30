using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// App 传输签名密钥（HMAC-SHA256 对称密钥环，change C2 sig-keyring-server）。
/// <para>形状照 <see cref="GameLoginTicketKeyEntity"/> 体系：Kid 版本化寻址、NotBefore/Expire 租约、
/// Rotate 双活、禁删保护；区别在算法为 HMAC 对称密钥（LoginTicket 为 RSA 非对称）。</para>
/// 单 key 失效（禁用/到期）仅拒用该 key 签名的请求，不影响其余 key（多版本客户端共存的基础）。</para>
/// </summary>
[SugarTable(null, "App 传输签名密钥")]
[IncrementTable]
public class AppSignatureKeyEntity : EntityBasic, IKeyRingEntity
{
    /// <summary>业务所属应用，必须由可信应用上下文写入。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }


    /// <summary>
    /// Key ID（如 sk-app-1001-20260817120000-a1b2），进入 v2 签名头与 message 串。
    /// <para>人可读、wire 稳定，对齐 LoginTicket Kid 的版本化风格；客户端固定用某 Kid 签名，
    /// 服务端按 Kid 精确择 key，实现多版本客户端各自持不同 key 共存。</para>
    /// </summary>
    [SugarColumn(ColumnDescription = "Key ID", Length = EntityStringLength.Length256)]
    public string Kid { get; set; } = string.Empty;

    /// <summary>
    /// HMAC 签名密钥。写入时由 SecretCrypto 按部署配置加密，管理端查询只返回脱敏占位。
    /// </summary>
    [SugarColumn(ColumnDescription = "HMAC 签名密钥", Length = EntityStringLength.Length1024)]
    public string Secret { get; set; } = string.Empty;

    /// <summary>
    /// 租约生效时间（Unix 秒）。null 表示无生效下限；生效条件为 NotBefore ≤ now 且 now &lt; Expire。
    /// <para>新 key 可预设未来生效时间实现定时切换；未到 NotBefore 的 key 拒签（20300003），防止提前泄出的密钥被使用。</para>
    /// </summary>
    [SugarColumn(ColumnDescription = "生效时间", IsNullable = true)]
    public long? NotBeforeTime { get; set; }

    /// <summary>
    /// 租约到期时间（Unix 秒）。null 表示永不过期；到期后 key 被查询自然排除，拒签（20300003）。
    /// <para>到期退场是 Rotate 轮换的主要路径：新 key 插入时给旧 key 设一个到期日，到点自动失活，无需人工干预。</para>
    /// </summary>
    [SugarColumn(ColumnDescription = "过期时间", IsNullable = true)]
    public long? ExpireTime { get; set; }

    /// <summary>
    /// 被轮换标记时间（Unix 秒）；null 表示从未被轮换。纯元数据，不参与验签判定。
    /// <para>Rotate 时给应用当前最新生效 key 打此标记，便于审计追溯「这把 key 是何时让位给新 key 的」；
    /// 被标记的 key 在租约/启用条件满足前仍可验签（双活窗口），是否退场只由 IsEnabled 与租约决定。</para>
    /// </summary>
    [SugarColumn(ColumnDescription = "被轮换时间", IsNullable = true)]
    public long? RotatedTime { get; set; }

    /// <summary>
    /// 备注。
    /// </summary>
    [SugarColumn(ColumnDescription = "备注", Length = EntityStringLength.Length1024, IsNullable = true)]
    public string Remark { get; set; } = null!;
}