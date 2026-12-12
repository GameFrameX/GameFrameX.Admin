using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 用户邮件
/// </summary>
[SugarTable(null, "用户邮件")]
[BusinessTable]
[IncrementTable]
public class GameUserEmailEntity : EntityBasic
{
    /// <summary>发起验证码的应用，校验时必须限定同一应用。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }


    /// <summary>
    /// 邮件的接收者的电子邮件地址。
    /// </summary>
    [SugarColumn(ColumnDescription = "邮件的接收者的电子邮件地址")]
    public string Email { get; set; } = null!;

    /// <summary>
    /// 用户名
    /// </summary>
    public string UserName { get; set; } = null!;

    /// <summary>
    /// 语言
    /// </summary>
    public string Language { get; set; } = null!;

    /// <summary>
    /// 模板ID
    /// </summary>
    public string TemplateId { get; set; } = null!;

    /// <summary>
    /// 验证码
    /// </summary>
    public string Code { get; set; } = null!;

    /// <summary>
    /// 邮件的过期日期。
    /// </summary>
    [SugarColumn(ColumnDescription = "邮件的过期日期", DefaultValue = "0")]
    public long ExpirationTime { get; set; }
}