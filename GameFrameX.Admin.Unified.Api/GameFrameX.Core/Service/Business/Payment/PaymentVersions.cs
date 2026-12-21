using System.Security.Cryptography;
using System.Text.Json;
using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Core.Service.Business;

/// <summary>支付配置写入事务中的版本发布和历史凭据核对。</summary>
public static class PaymentVersions
{
    public static string Fingerprint(string channel, string json)
    {
        var fields = channel switch
        {
            "wechat" => new[] { "WechatPayAppId", "WechatPayMerchantId" },
            "wechatminigame" => new[] { "AppId", "OfferId" },
            "alipay" => new[] { "AliPayAppId" },
            "apple" => new[] { "ApplePaymentBundleId" },
            "google" => new[] { "GooglePaymentPackageName" },
            "xsolla" => Array.Empty<string>(),
            _ => throw new InvalidOperationException("未注册的支付渠道")
        };
        using var document = JsonDocument.Parse(json);
        var values = new List<string> { channel };
        foreach (var name in fields)
        {
            var property = document.RootElement.EnumerateObject().SingleOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (property.Value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(property.Value.GetString()))
                throw new InvalidOperationException($"缺少商户身份字段 {name}");
            values.Add(property.Value.GetString()!);
        }
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(values, JsonSerializerOptions.Default)));
    }

    /// <summary>调用方在同一事务内写入配置并切换当前版本。旧指针比较避免并发覆盖。</summary>
    public static async Task PublishAsync(ISqlSugarClient db, GamePaymentConfigEntity config, string plain)
    {
        if (db.Ado.Transaction == null || config.Id <= 0 || config.ApplicationId <= 0 || config.PackageId <= 0)
            throw new InvalidOperationException("发布版本必须有可信配置和事务");
        if (config.PayChannel == "wechatminigame")
        {
            if (!SecretCrypto.IsEncrypted(config.ConfigJson)) throw new InvalidOperationException("小游戏支付配置必须加密");
            var other = await db.Queryable<GamePaymentConfigEntity>().ClearFilter().SingleAsync(c =>
                c.ApplicationId == config.ApplicationId && c.PackageId == config.PackageId && c.PayChannel == config.PayChannel &&
                c.IsSandbox != config.IsSandbox && c.IsDeleted == false && c.IsEnabled == true);
            if (other != null)
            {
                using var existing = JsonDocument.Parse(PaymentConfigCrypto.DecryptConfigJson(config.PayChannel, other.ConfigJson));
                using var incoming = JsonDocument.Parse(plain);
                foreach (var field in new[] { "AppId", "AppSecret", "MessagePushToken", "MessagePushEncodingAesKey", "RequirePurchaseEnvelope" })
                {
                    if (!existing.RootElement.TryGetProperty(field, out var previousField) ||
                        !incoming.RootElement.TryGetProperty(field, out var nextField) ||
                        !JsonElement.DeepEquals(previousField, nextField))
                        throw new InvalidOperationException("小游戏两种环境必须使用相同登录和推送凭据");
                }
            }
        }
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var previous = config.CurrentVersionId;
        long number = 1;
        if (previous != null)
        {
            var current = await db.Queryable<GamePaymentConfigVersionEntity>().SingleAsync(v => v.Id == previous && v.ConfigId == config.Id &&
                v.ApplicationId == config.ApplicationId && v.PackageId == config.PackageId && v.PayChannel == config.PayChannel &&
                v.IsSandbox == config.IsSandbox && v.RevokedTime == null);
            if (current == null) throw new InvalidOperationException("配置维度不可变，请新增配置");
            number = checked(current.VersionNumber + 1);
            if (await db.Updateable<GamePaymentConfigVersionEntity>().SetColumns(v => v.SupersededTime == now)
                .Where(v => v.Id == previous && v.SupersededTime == null).ExecuteCommandAsync() != 1)
                throw new InvalidOperationException("配置已被其他操作员更新");
        }
        var version = new GamePaymentConfigVersionEntity
        {
            Id = GameFrameX.Foundation.Utility.DistributedSystem.Snowflake.SnowFlakeIdHelper.Instance.NextId(),
            ConfigId = config.Id, ApplicationId = config.ApplicationId, PackageId = config.PackageId,
            PayChannel = config.PayChannel, IsSandbox = config.IsSandbox, VersionNumber = number,
            ConfigJson = config.ConfigJson, MerchantFingerprint = Fingerprint(config.PayChannel, plain), CreatedTime = now
        };
        await db.Insertable(version).ExecuteCommandAsync();
        var changed = await db.Updateable<GamePaymentConfigEntity>().SetColumns(c => c.CurrentVersionId == version.Id)
            .Where(c => c.Id == config.Id && c.CurrentVersionId == previous).ExecuteCommandAsync();
        if (changed != 1) throw new InvalidOperationException("版本指针已变更");
        config.CurrentVersionId = version.Id;
    }
}
