using GameFrameX.Core.Logging;
using GameFrameX.Core.Service.Business;
using SqlSugar;
using GameFrameX.Core.Service.Message;
using GameFrameX.Email.Abstract;
using GameFrameX.Email.TencentSes;

namespace GameFrameX.Client.Api.Services.Email;

/// <summary>
/// 从主库读取业务邮件配置并发送，未配置或凭据不完整时禁止回退系统邮件。
/// </summary>
public sealed class EmailSender : IEmailSender
{
    private readonly ISqlSugarClient _database;
    private readonly IHttpContextAccessor? _httpContextAccessor;

    public EmailSender(ISqlSugarClient database, IHttpContextAccessor? httpContextAccessor = null)
    {
        _database = database;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc />
    public async Task<bool> SendTemplateAsync(EmailPurpose purpose, string receiverEmail, ulong templateId, string subject, IDictionary<string, string> templateData)
    {
        var snapshot = await GetSnapshotAsync(purpose);
        if (snapshot == null)
        {
            LogHelper.Warning($"业务邮件未配置或凭据不完整，purpose={purpose}；禁止 fallback 到系统邮件。");
            return false;
        }

        if (!EmailSenderRegistry.TryGet(snapshot.Provider, out var sender))
        {
            LogHelper.Warning($"业务邮件 Provider 未注册：{snapshot.Provider}；禁止 fallback 到系统邮件。");
            return false;
        }

        var options = new EmailSendOptions
        {
            FromEmailAddress = snapshot.FromEmailAddress,
            FromDisplayName = snapshot.DefaultFromName,
            ReceiverEmail = receiverEmail,
            Subject = ApplySubjectPrefix(snapshot, subject),
            Body = string.Empty,
            TemplateId = templateId,
            TemplateDataJson = SendEmailTemplateDataMapper.FromDictionary(templateData).ToJson(),
            SecretId = snapshot.FromEmailSecretId,
            SecretKey = snapshot.FromEmailSecretKey
        };

        ClientRequestTrace.Current?.Step("等待邮件服务响应");
        var result = await sender.SendAsync(options);
        ClientRequestTrace.Current?.Write($"邮件发送成功={result.IsSuccess}");
        return result.IsSuccess;
    }

    /// <inheritdoc />
    public async Task<string?> GetFromEmailAddressAsync()
    {
        var snapshot = await GetSnapshotAsync(EmailPurpose.Default);
        return snapshot?.FromEmailAddress;
    }

    /// <inheritdoc />
    public async Task<EmailOptionsSnapshot?> GetSnapshotAsync(EmailPurpose purpose)
    {
        var context = _httpContextAccessor?.HttpContext ?? throw new BadHttpRequestException("缺少可信应用上下文", 403);
        ClientRequestTrace.Current?.Step("解析邮件应用");
        var applicationId = await new ApplicationRuntimeResolver(_database).RequireAsync(context);
        ClientRequestTrace.Current?.Step("读取邮件服务配置");
        var entity = await EmailConfigSelector.SelectAsync(_database, (int)purpose, applicationId);
        if (entity == null)
        {
            return null;
        }

        // ：邮件凭据读取边界解密（起库内密文；无前缀明文直通兼容存量行；
        // 进程级密文缓存兜底，避免每次发送 PBKDF2 派生）。实体为本次查询的请求本地实例，改写无副作用。
        entity.FromEmailSecretId = SecretCrypto.DecryptCached(entity.FromEmailSecretId) ?? string.Empty;
        entity.FromEmailSecretKey = SecretCrypto.DecryptCached(entity.FromEmailSecretKey) ?? string.Empty;

        if (string.IsNullOrWhiteSpace(entity.FromEmailAddress) ||
            string.IsNullOrWhiteSpace(entity.FromEmailSecretId) ||
            string.IsNullOrWhiteSpace(entity.FromEmailSecretKey))
        {
            return null;
        }

        return new EmailOptionsSnapshot
        {
            Id = entity.Id,
            Purpose = entity.Purpose,
            Provider = entity.Provider,
            Region = entity.Region,
            TemplateSet = entity.TemplateSet,
            FromEmailAddress = entity.FromEmailAddress,
            DefaultFromName = entity.DefaultFromName,
            DefaultSubjectPrefix = entity.DefaultSubjectPrefix,
            FromEmailSecretId = entity.FromEmailSecretId,
            FromEmailSecretKey = entity.FromEmailSecretKey
        };
    }

    private static string ApplySubjectPrefix(EmailOptionsSnapshot snapshot, string subject)
    {
        if (string.IsNullOrWhiteSpace(snapshot.DefaultSubjectPrefix))
        {
            return subject;
        }

        return $"{snapshot.DefaultSubjectPrefix}{subject}";
    }
}