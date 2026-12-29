using GameFrameX.Entity.Enum;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Entity.Business.Game.App;
using System.Text.Json;
using GameFrameX.Core.Serialization;
using GameFrameX.Application.ClientDelivery.GamePaymentConfig;
using GameFrameX.Client.Api.Services;
using GameFrameX.Core.Service.Business;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.AliPay;
using GameFrameX.Payment.Wechat;
using SqlSugar;

namespace GameFrameX.Client.Api.Integrations.Payment;

/// <summary>
/// 支付配置提供器实现
/// </summary>
public class PaymentOptionSettingProvider : IPaymentOptionSettingProvider
{
    public const string PaymentIsSandboxKey = "PaymentIsSandbox";
    internal const string BoundVersion = "PaymentConfigVersionId";
    public const string PackageIdKey = "PackageId";

    /// <summary>
    /// 支付宝公开回调端点路由段（应用与分包为必填路径段）。
    /// </summary>
    private const string AliPayNotifyCallbackRoute = "NotifyAliPay";

    /// <summary>
    /// 微信支付公开回调端点路由段（应用与分包为必填路径段）。
    /// </summary>
    private const string WechatPayNotifyCallbackRoute = "NotifyWeChatPay";

    private readonly ISqlSugarClient _database;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// 支付配置提供器实现
    /// </summary>
    public PaymentOptionSettingProvider(ISqlSugarClient database, IHttpContextAccessor httpContextAccessor)
    {
        _database = database;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// 获取指定支付渠道的配置
    /// </summary>
    /// <param name="channelName">渠道名称</param>
    /// <returns>支付配置</returns>
    public IPaymentOptionSetting GetOptionSetting(string channelName)
    {
#pragma warning disable CS8603 // 接口 IPaymentOptionSettingProvider 签名非空（跨项目），未匹配时 FirstOrDefault 返回 null 是契约语义
        return GetOptionSettings(channelName).FirstOrDefault();
#pragma warning restore CS8603
    }

    /// <summary>
    /// 获取指定支付渠道的候选配置
    /// </summary>
    /// <param name="channelName">渠道名称</param>
    /// <returns>支付配置列表</returns>
    public IEnumerable<IPaymentOptionSetting> GetOptionSettings(string channelName)
    {
        var normalizedChannel = NormalizeChannel(channelName);
        if (string.IsNullOrWhiteSpace(normalizedChannel))
        {
            return Array.Empty<IPaymentOptionSetting>();
        }

        var context = _httpContextAccessor.HttpContext;
        var packageId = ResolveCurrentPackageId(context, _database);
        // 无有效分包时不能退回全局配置；应用配置必须与分包归属一致。
        if (!packageId.HasValue) { return Array.Empty<IPaymentOptionSetting>(); }
        var configs = GetPaymentConfigs(normalizedChannel, packageId);
        if (context != null && (context.Items.ContainsKey(PublicCallbackRouteContext.ItemKey) ||
                                context.Request.RouteValues.ContainsKey("appId")))
            { return GetCallbackVersions(context, packageId.Value, normalizedChannel, configs); }
        if (context != null && context.Items.ContainsKey(PaymentIsSandboxKey))
        {
            context.Items.Remove(BoundVersion);
            if (configs.Count == 1 && configs[0].CurrentVersionId is > 0)
            {
                var config = configs[0];
                var bound = _database.Queryable<GamePaymentConfigVersionEntity>().First(v =>
                    v.Id == config.CurrentVersionId && v.ConfigId == config.Id && v.ApplicationId == config.ApplicationId &&
                    v.PackageId == config.PackageId && v.PayChannel == normalizedChannel && v.IsSandbox == config.IsSandbox &&
                    v.RevokedTime == null && v.SupersededTime == null && v.IsDeleted == false);
                if (bound == null) { return Array.Empty<IPaymentOptionSetting>(); }
                var plain = PaymentConfigCrypto.DecryptConfigJson(normalizedChannel, bound.ConfigJson);
                if (PaymentVersions.Fingerprint(normalizedChannel, plain) != bound.MerchantFingerprint) { return Array.Empty<IPaymentOptionSetting>(); }
                var option = DeserializeOptionSetting(normalizedChannel, plain);
                if (option == null) { return Array.Empty<IPaymentOptionSetting>(); }
                context.Items[BoundVersion] = bound.Id;
                return new[] { NormalizeCallbackNotifyUrl(normalizedChannel, option, packageId) };
            }
        }
        return configs
               .Where(config => !string.IsNullOrWhiteSpace(config.ConfigJson))
               // ：支付配置读取边界字段级解密（起库内敏感字段密文；
               // DecryptConfigJson 自带密文→明文进程缓存；未注册渠道 schema 未知的字段原样透传）
               .Select(config => DeserializeOptionSetting(normalizedChannel, PaymentConfigCrypto.DecryptConfigJson(normalizedChannel, config.ConfigJson)))
               .OfType<IPaymentOptionSetting>()
               // ：回调通知地址按当前 {packageId} 回调路由运行期补全/规范化，
               // 保证提交给网关的地址能命中公开回调端点（详见 NormalizeCallbackNotifyUrl）
               .Select(setting => NormalizeCallbackNotifyUrl(normalizedChannel, setting, packageId))
               .ToList();
    }

    /// <summary>
    /// 获取指定类型的支付配置
    /// </summary>
    /// <typeparam name="T">配置类型</typeparam>
    /// <param name="channelName">渠道名称</param>
    /// <returns>支付配置</returns>
    public T GetOptionSetting<T>(string channelName) where T : class, IPaymentOptionSetting
    {
#pragma warning disable CS8603 // 接口 IPaymentOptionSettingProvider 签名非空（跨项目），类型不匹配时 as 返回 null 是契约语义
        return GetOptionSetting(channelName) as T;
#pragma warning restore CS8603
    }

    /// <summary>
    /// 获取指定类型的候选支付配置
    /// </summary>
    /// <typeparam name="T">配置类型</typeparam>
    /// <param name="channelName">渠道名称</param>
    /// <returns>支付配置列表</returns>
    public IEnumerable<T> GetOptionSettings<T>(string channelName) where T : class, IPaymentOptionSetting
    {
        return GetOptionSettings(channelName).OfType<T>().ToList();
    }

    /// <summary>
    /// 查询指定渠道的候选支付配置（packageId 由调用方一次解析后传入，供查询与回调地址规范化共用）。
    /// </summary>
    /// <param name="channelName">渠道名称（已小写规范化）。</param>
    /// <param name="packageId">当前上下文分包标识。</param>
    /// <returns>候选支付配置列表。</returns>
    private List<GamePaymentConfigEntity> GetPaymentConfigs(string channelName, long? packageId)
    {
        var context = _httpContextAccessor.HttpContext;
        var db = _database;
        var environments = GetRequestedEnvironments(context);
        var packageIdValue = packageId.GetValueOrDefault();
        var package = db.Queryable<GameAppPackageEntity>().First(x => x.Id == packageIdValue && x.IsEnabled == true && x.IsDeleted == false);
        if (package == null || package.ApplicationId <= 0) { return new List<GamePaymentConfigEntity>(); }
        var applicationId = package.ApplicationId;
        var effective = ResolveEffectivePackage(db, package);
        if (effective == null) { return new List<GamePaymentConfigEntity>(); }
        var effectiveId = effective.Id;
        var query = db.Queryable<GamePaymentConfigEntity>()
                      .Where(u => u.ApplicationId == applicationId && u.PayChannel == channelName && u.IsEnabled == true &&
                                  u.IsDeleted == false && u.PackageId == effectiveId);
        if (environments.Length == 1)
        {
            var isSandbox = environments[0];
            query = query.Where(u => u.IsSandbox == isSandbox);
        }

        return query.ToList()
                    .GroupBy(u => u.IsSandbox)
                    .Select(group => GamePaymentConfigService.PickBestConfig(group, effectiveId))
                    .OfType<GamePaymentConfigEntity>()
                    .OrderBy(u => u.IsSandbox)
                    .ToList();
    }

    private IReadOnlyList<IPaymentOptionSetting> GetCallbackVersions(HttpContext context, long sourceId, string channel,
        List<GamePaymentConfigEntity> current)
    {
        var app = _database.Queryable<GameAppPackageEntity>().Single(p => p.Id == sourceId).ApplicationId;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var registeredEndpoint = channel is "apple" or "xsolla";
        var ids = current.Where(c => c.CurrentVersionId.HasValue).Select(c => c.CurrentVersionId!.Value).ToList();
        var versions = _database.Queryable<GamePaymentConfigVersionEntity>()
            .Where(v => v.ApplicationId == app && v.PayChannel == channel && v.RevokedTime == null && v.IsDeleted == false)
            .Where(v => ids.Contains(v.Id) || SqlFunc.Subqueryable<GameOrderEntity>().Where(o =>
                o.ApplicationId == app && ((registeredEndpoint && o.EffectivePackageId == sourceId) ||
                (!registeredEndpoint && o.SourcePackageId == sourceId)) && o.EffectivePackageId == v.PackageId &&
                o.PaymentConfigVersionId == v.Id && o.PayChannel == channel && o.IsSandbox == v.IsSandbox &&
                o.IsDeleted == false && o.Status != OrderStatusEnum.Voided &&
                (o.Status != OrderStatusEnum.Unpaid || o.ExpiresAt > now)).Any())
            .OrderByDescending(v => v.VersionNumber).ToList();
        var proof = new CallbackVersions();
        context.Items[typeof(CallbackVersions)] = proof;
        foreach (var version in versions)
        {
            var plain = PaymentConfigCrypto.DecryptConfigJson(channel, version.ConfigJson);
            if (PaymentVersions.Fingerprint(channel, plain) != version.MerchantFingerprint) { continue; }
            var setting = DeserializeOptionSetting(channel, plain);
            if (setting != null) { proof.Options.Add(setting, version); }
        }
        if (proof.Options.Count == 0)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            context.Response.OnStarting(() =>
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            });
        }
        return proof.Options.Keys.ToList();
    }

    internal static IPaymentOptionSetting? ForOriginalOrder(ISqlSugarClient database, GameOrderEntity order, string channel)
    {
        if (order.PaymentConfigVersionId is not > 0) { return null; }
        var version = database.Queryable<GamePaymentConfigVersionEntity>().ClearFilter()
            .First(v => v.Id == order.PaymentConfigVersionId && v.ApplicationId == order.ApplicationId &&
                v.PackageId == order.EffectivePackageId && v.PayChannel == channel && v.IsSandbox == order.IsSandbox &&
                v.RevokedTime == null && v.IsDeleted == false);
        if (version == null) { return null; }
        var plain = PaymentConfigCrypto.DecryptConfigJson(channel, version.ConfigJson);
        return PaymentVersions.Fingerprint(channel, plain) == version.MerchantFingerprint
            ? DeserializeOptionSetting(channel, plain) : null;
    }

    private static IPaymentOptionSetting? DeserializeOptionSetting(string channelName, string configJson)
    {
        var optionType = PaymentChannelRegistry.GetOptionType(channelName);
        if (optionType == null)
        {
            return null;
        }

        try
        {
            return JsonHelper.Deserialize(configJson, optionType, JsonSerializerOptionsProvider.PlainCaseInsensitive) as IPaymentOptionSetting;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            LogHelper.Error($"支付配置JSON解析失败 - channel:{channelName}, error:{ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 按公开回调路由规范化支付渠道的回调通知地址：站点根地址自动补全路由段
    /// （含当前分包段）；旧地址无法识别时置空并由支付处理器按「通知地址未配置」拒绝下单，避免网关回调打在无法命中的地址上
    /// 导致已付款订单不发货。其余渠道地址原样透传。
    /// </summary>
    /// <param name="channelName">渠道名称（已小写规范化）。</param>
    /// <param name="setting">反序列化后的支付配置。</param>
    /// <param name="packageId">当前上下文分包标识。</param>
    /// <returns>回调地址规范化后的支付配置。</returns>
    private IPaymentOptionSetting NormalizeCallbackNotifyUrl(string channelName, IPaymentOptionSetting setting, long? packageId)
    {
        if (setting is AliPayOptionSetting aliPayOptionSetting)
        {
            aliPayOptionSetting.AliPayNotifyUrl = BuildCallbackNotifyUrl(channelName, aliPayOptionSetting.AliPayNotifyUrl, AliPayNotifyCallbackRoute, packageId) ?? string.Empty;
            return aliPayOptionSetting;
        }

        if (setting is WechatPayOptionSetting wechatPayOptionSetting)
        {
            wechatPayOptionSetting.WechatPayNotifyUrl = BuildCallbackNotifyUrl(channelName, wechatPayOptionSetting.WechatPayNotifyUrl, WechatPayNotifyCallbackRoute, packageId) ?? string.Empty;
            return wechatPayOptionSetting;
        }

        return setting;
    }

    /// <summary>
    /// 单条配置的回调地址规范化：空值保持原样（由处理器既有「未配置」校验拒绝），
    /// 可识别地址交 <see cref="PublicCallbackNotifyUrlBuilder"/> 重建，无法识别返回 null。
    /// </summary>
    /// <param name="channelName">渠道名称。</param>
    /// <param name="configuredNotifyUrl">配置的回调通知地址。</param>
    /// <param name="callbackRoute">回调端点路由段。</param>
    /// <param name="packageId">当前上下文分包标识。</param>
    /// <returns>规范化后的回调地址；无法识别时 null。</returns>
    private string? BuildCallbackNotifyUrl(string channelName, string? configuredNotifyUrl, string callbackRoute, long? packageId)
    {
        if (string.IsNullOrWhiteSpace(configuredNotifyUrl))
        {
            return configuredNotifyUrl;
        }

        var applicationId = _database.Queryable<GameAppPackageEntity>().Where(x => x.Id == packageId).Select(x => x.ApplicationId).First();
        var normalizedNotifyUrl = PublicCallbackNotifyUrlBuilder.Build(configuredNotifyUrl, callbackRoute, applicationId, packageId);
        if (normalizedNotifyUrl == null)
        {
            LogHelper.Error($"支付回调通知地址无法映射到回调路由，已拒绝：channel={channelName} notifyUrl={configuredNotifyUrl}");
        }

        return normalizedNotifyUrl;
    }

    /// <summary>按已验证应用约束分包；分包只取服务端已核对的上下文（回调路由或下单入口写入 Items），缺分包时不回退。</summary>
    private static long? ResolveCurrentPackageId(HttpContext? context, ISqlSugarClient db)
    {
        if (context == null) { return null; }
        long? applicationId = null;
        if (context.Items.ContainsKey(ApplicationRuntimeResolver.VerifiedSignatureKeyItem)
            || context.Items.ContainsKey(ApplicationRuntimeResolver.VerifiedLegacySignatureItem))
        {
            try { applicationId = new ApplicationRuntimeResolver(db).RequireAsync(context).GetAwaiter().GetResult(); }
            catch (BadHttpRequestException) { return null; }
        }
        var packageId = GetCurrentPackageId(context);
        if (!packageId.HasValue) { return null; }
        var package = db.Queryable<GameAppPackageEntity>().First(u => u.Id == packageId.Value && u.IsEnabled == true);
        return PackageMatchesScope(package) && (!applicationId.HasValue || package.ApplicationId == applicationId.Value) ? packageId : null;
    }

    public static bool PackageMatchesScope(GameAppPackageEntity? package)
    {
        return package != null && package.IsEnabled == true && package.IsDeleted == false && package.ApplicationId > 0;
    }

    /// <summary>
    /// 读取服务端已核对的分包标识（回调路由经中间件、下单入口经包身份核对后写入 Items），供支付配置定位与回调地址构造复用。
    /// 不读请求头与查询参数：客户端分包只从签名覆盖的请求体读取，入口核对见 <see cref="PaymentPackageScope"/>。
    /// </summary>
    /// <param name="context">当前 HTTP 上下文，可为 null。</param>
    /// <returns>有效的分包标识；未写入时为 null。</returns>
    public static long? GetCurrentPackageId(HttpContext? context)
    {
        if (context == null)
        {
            return null;
        }

        return context.Items.TryGetValue(PackageIdKey, out var packageIdObj) &&
               long.TryParse(packageIdObj?.ToString(), out var packageId)
            ? packageId
            : null;
    }

    private static bool[] GetRequestedEnvironments(HttpContext? context)
    {
        if (context == null)
        {
            return new[] { false, true, };
        }

        if (context.Items.TryGetValue(PaymentIsSandboxKey, out var sandboxObj) &&
            sandboxObj != null &&
            bool.TryParse(sandboxObj.ToString(), out var sandboxFromContext))
        {
            return new[] { sandboxFromContext, };
        }

        // 回调在尚未定位原单前保留两种候选，外部请求不能筛选环境。
        return new[] { false, true };
    }

    private static string? NormalizeChannel(string channelName)
    {
        return channelName?.Trim().ToLowerInvariant();
    }

    /// <summary>关闭优先，继承时禁止任何自有槽位，母包必须同应用且直接提供配置。</summary>
    internal static GameAppPackageEntity? ResolveEffectivePackage(ISqlSugarClient db, GameAppPackageEntity source)
        => ResolveEffectivePackage(db, source, out _);

    internal static GameAppPackageEntity? ResolveEffectivePackage(ISqlSugarClient db, GameAppPackageEntity source, out string reason)
    {
        reason = PaymentPackageScope.RejectedMessage;
        if (!PackageMatchesScope(source)) { return null; }
        if (source.PlatformInheritanceMode == InheritanceModeEnum.Override) { return source; }
        reason = "分包已关闭支付";
        if (source.PlatformInheritanceMode != InheritanceModeEnum.Inherit) { return null; }
        reason = "继承与自有配置冲突";
        if (db.Queryable<GamePaymentConfigEntity>().ClearFilter().Any(x => x.PackageId == source.Id && x.IsDeleted == false)) { return null; }
        reason = "继承不成立";
        if (source.PackageKind != PackageKindEnum.Derived || source.ParentPackageId is not > 0 || source.ParentPackageId == source.Id) { return null; }
        var parentId = source.ParentPackageId.Value;
        var parent = db.Queryable<GameAppPackageEntity>().ClearFilter().First(x => x.Id == parentId && x.ApplicationId == source.ApplicationId);
        if (parent == null || parent.ParentPackageId != null || parent.PackageKind == PackageKindEnum.Derived ||
            parent.PlatformInheritanceMode == InheritanceModeEnum.Inherit) { return null; }
        reason = "母包支付已关闭";
        return PackageMatchesScope(parent) && parent.PlatformInheritanceMode == InheritanceModeEnum.Override ? parent : null;
    }

    internal static string MissingReason(ISqlSugarClient db, GameAppPackageEntity source, string channel, bool sandbox)
    {
        if (source.PlatformInheritanceMode == InheritanceModeEnum.Inherit) { return "母包缺配置"; }
        return db.Queryable<GamePaymentConfigEntity>().ClearFilter().Any(c => c.PackageId == source.Id && c.ApplicationId == source.ApplicationId &&
            c.PayChannel == channel && c.IsSandbox == sandbox && c.IsDeleted == false && c.IsEnabled == false) ? "支付配置已停用" : "缺配置";
    }
}
