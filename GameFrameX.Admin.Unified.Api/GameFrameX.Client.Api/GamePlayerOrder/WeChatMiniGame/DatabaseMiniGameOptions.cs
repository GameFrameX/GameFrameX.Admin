using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using System.Text.Json;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Payment.WechatMiniGame;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame;

/// <summary>只按已验证应用与来源包读取共享身份。回查不重新选择商户或环境。</summary>
public sealed class DatabaseMiniGameOptions : IWeChatMiniGameOptionsProvider
{
    private readonly ISqlSugarClient _db;

    public DatabaseMiniGameOptions(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>在开放登录前检查每个启用槽位的当前密文、版本归属与跨环境共享身份。错误不暴露凭据。</summary>
    public void ValidateStartup()
    {
        var slots = _db.Queryable<GamePaymentConfigEntity>().ClearFilter()
            .Where(c => c.PayChannel == "wechatminigame" && c.IsEnabled == true && c.IsDeleted == false).ToList();
        var owners = new Dictionary<long, HashSet<string>>();
        foreach (var package in slots.GroupBy(c => new { c.ApplicationId, c.PackageId }))
        {
            if (package.Key.ApplicationId <= 0 || package.Key.PackageId <= 0 || package.GroupBy(c => c.IsSandbox).Any(g => g.Count() > 1))
            {
                throw new InvalidOperationException("小游戏分包或支付环境槽位无效");
            }

            var available = new GamePlayerOrderOptions();
            foreach (var slot in package)
            {
                var latest = _db.Queryable<GamePaymentConfigVersionEntity>().ClearFilter()
                    .Where(v => v.ConfigId == slot.Id).OrderByDescending(v => v.VersionNumber).First();
                if (latest == null || latest.VersionNumber <= 0 || latest.Id != slot.CurrentVersionId || latest.SupersededTime != null)
                {
                    throw new InvalidOperationException($"小游戏配置版本无效或回退，配置 {slot.Id}");
                }

                var value = FindBound(slot.ApplicationId, slot.PackageId, slot.PackageId,
                    slot.IsSandbox ? "sandbox" : "release", slot.CurrentVersionId);
                if (value == null || value.ConfigId != slot.Id || !value.Enabled)
                {
                    throw new InvalidOperationException($"小游戏当前版本不可用，配置 {slot.Id}");
                }

                available.WeChatMiniGames.Add(value);
            }

            var shared = new WeChatMiniGameOptionsProvider(available).FindForPackage(package.Key.ApplicationId, package.Key.PackageId);
            if (shared == null)
            {
                throw new InvalidOperationException($"小游戏登录或推送凭据不一致，分包 {package.Key.PackageId}");
            }

            if (!owners.TryGetValue(package.Key.ApplicationId, out var identifiers))
            {
                owners[package.Key.ApplicationId] = identifiers = new HashSet<string>(StringComparer.Ordinal);
            }

            if (!identifiers.Add(shared.AppId))
            {
                throw new InvalidOperationException($"同一小游戏身份不能绑定多个分包，分包 {package.Key.PackageId}");
            }
        }
    }

    /// <summary>登录仅取得两个环境一致的共享身份，不能借此选择支付环境。</summary>
    public WeChatMiniGameOptions? FindForPackage(long applicationId, long? packageId)
    {
        if (packageId is not > 0)
        {
            return null;
        }

        var available = Current(applicationId, packageId.Value);
        return new WeChatMiniGameOptionsProvider(available).FindForPackage(applicationId, packageId);
    }

    /// <summary>仅新单按可信角色环境选取生效包当前支付版本。</summary>
    public WeChatMiniGameOptions? FindPayment(long applicationId, long packageId, string environment)
    {
        var available = Current(applicationId, packageId);
        return new WeChatMiniGameOptionsProvider(available).FindPayment(applicationId, packageId, environment);
    }

    /// <summary>普通推送使用共享身份，原单仍在使用的旧凭据也参与验证。</summary>
    public IEnumerable<WeChatMiniGameOptions> PushCredentials(long applicationId, long packageId)
    {
        var current = FindForPackage(applicationId, packageId);
        if (current != null)
        {
            yield return current;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        ClientRequestTrace.Current?.Step("回查在途订单支付版本");
        var versions = _db.Queryable<GamePaymentConfigVersionEntity>()
            .Where(v => v.ApplicationId == applicationId && v.PayChannel == "wechatminigame" && v.RevokedTime == null && v.IsDeleted == false)
            .Where(v => SqlFunc.Subqueryable<GamePlayerOrderEntity>().Where(o =>
                o.ApplicationId == applicationId && o.SourcePackageId == packageId && o.EffectivePackageId == v.PackageId &&
                o.PaymentConfigVersionId == v.Id && o.ChannelConfigRevision == v.Id && o.PayChannel == "wechatminigame" && o.IsDeleted == false &&
                (o.PaidAt != null || o.ExpiresAt > now)).Any()).ToList();
        foreach (var row in versions)
        {
            var bound = FindBound(applicationId, packageId, row.PackageId, row.IsSandbox ? "sandbox" : "release", row.Id);
            if (bound == null)
            {
                continue;
            }

            yield return new WeChatMiniGameOptions
            {
                ApplicationId = applicationId, PackageId = packageId, AppId = bound.AppId,
                MessagePushToken = bound.MessagePushToken, MessagePushEncodingAesKey = bound.MessagePushEncodingAesKey
            };
        }
    }

    private GamePlayerOrderOptions Current(long applicationId, long packageId)
    {
        var available = new GamePlayerOrderOptions();
        ClientRequestTrace.Current?.Step("查询小游戏来源分包");
        var source = _db.Queryable<GameAppPackageEntity>().First(x => x.Id == packageId && x.ApplicationId == applicationId);
        if (source == null)
        {
            return available;
        }

        ClientRequestTrace.Current?.Step("查找小游戏支付分包");
        var effective = GamePlayerOrderPaymentPackage.ResolveEffectivePackage(_db, source);
        if (effective == null)
        {
            return available;
        }

        ClientRequestTrace.Current?.Step("查询启用的小游戏支付配置");
        var slots = _db.Queryable<GamePaymentConfigEntity>().Where(x => x.ApplicationId == applicationId &&
                                                                        x.PackageId == effective.Id && x.PayChannel == "wechatminigame" && x.IsEnabled == true && x.IsDeleted == false).ToList();
        foreach (var slot in slots)
        {
            var item = FindBound(applicationId, packageId, effective.Id, slot.IsSandbox ? "sandbox" : "release", slot.CurrentVersionId);
            if (item == null || item.ConfigId != slot.Id)
            {
                return new GamePlayerOrderOptions();
            }

            available.WeChatMiniGames.Add(item);
        }

        return available;
    }

    /// <summary>绑定版本可以已被替代，不能已作废。来源包单独进入商户作用域。</summary>
    public WeChatMiniGameOptions? FindBound(long applicationId, long source, long effective, string environment, long? versionId)
    {
        if (versionId is not > 0 || source <= 0 || effective <= 0 || environment is not ("release" or "sandbox"))
        {
            return null;
        }

        var sandbox = environment == "sandbox";
        ClientRequestTrace.Current?.Step("查询支付版本", $"版本={versionId} 环境={environment}");
        var row = _db.Queryable<GamePaymentConfigVersionEntity>().First(v => v.Id == versionId && v.ApplicationId == applicationId &&
                                                                             v.PackageId == effective && v.PayChannel == "wechatminigame" && v.IsSandbox == sandbox && v.RevokedTime == null && v.IsDeleted == false);
        if (row == null)
        {
            return null;
        }

        ClientRequestTrace.Current?.Step("解密支付配置");
        var plain = PaymentConfigCrypto.DecryptConfigJson(row.PayChannel, row.ConfigJson);
        ClientRequestTrace.Current?.Step("核对支付配置与商户指纹");
        var value = JsonHelper.Deserialize<WeChatMiniGameOptions>(plain, JsonSerializerOptions.Web);
        if (value == null || PaymentVersions.Fingerprint(row.PayChannel, plain) != row.MerchantFingerprint)
        {
            return null;
        }

        value.ApplicationId = applicationId;
        value.PackageId = source;
        value.EffectivePackageId = effective;
        value.VersionId = row.Id;
        value.ConfigId = row.ConfigId;
        value.Environment = environment;
        return value.IsUsable() ? value : null;
    }
}