using GameFrameX.Foundation.Json;
using System.Security.Cryptography;
using System.Text.Json;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Core.Service.Business;

/// <summary>支付配置写入事务中的版本发布和历史凭据核对。</summary>
public static class PaymentVersions
{
    /// <summary>按渠道规范化身份字段，凭据轮换不改变商户。Xsolla 无独立身份字段，只以渠道分组。</summary>
    public static string Fingerprint(string channel, string json)
    {
        var fields = channel switch
        {
            "wechat" => new[] { "WechatPayAppId", "WechatPayMerchantId" }, // c406-keep（C426 历史协议键：凭据指纹字段名）
            "wechatminigame" => new[] { "AppId", "OfferId" }, // c406-keep（C424 D10 微信小游戏原生凭据指纹字段名）
            "alipay" => new[]
            {
                Payment.Abstract.PaymentChannelRegistry.GetOptionType(channel)
                    .GetProperties().Single(property => Attribute.GetCustomAttribute(property,
                        typeof(Payment.Abstract.PaymentFieldAttribute)) is Payment.Abstract.PaymentFieldAttribute { MerchantIdentity: true }).Name
            },
            "apple" => new[] { "ApplePaymentBundleId" },
            "google" => new[] { "GooglePaymentPackageName" },
            "xsolla" => Array.Empty<string>(),
            _ => throw new InvalidOperationException("未注册的支付渠道")
        };
        using (var document = JsonDocument.Parse(json))
        {
            var values = new List<string> { channel };
            foreach (var name in fields)
            {
                var property = document.RootElement.EnumerateObject().SingleOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (property.Value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(property.Value.GetString()))
                {
                    throw new InvalidOperationException($"缺少商户身份字段 {name}");
                }

                values.Add(property.Value.GetString()!);
            }

            return Convert.ToHexString(SHA256.HashData(JsonHelper.SerializeToUtf8Bytes(values, JsonSerializerOptions.Default)));
        }
    }

    /// <summary>调用方在同一事务内写入配置并切换当前版本。旧指针比较避免并发覆盖。</summary>
    public static async Task PublishAsync(ISqlSugarClient db, GamePaymentConfigEntity config, string plain)
    {
        if (db.Ado.Transaction == null || config.Id <= 0 || config.ApplicationId <= 0 || config.PackageId <= 0)
        {
            throw new InvalidOperationException("发布版本必须有可信配置和事务");
        }

        if (config.PayChannel == "wechatminigame")
        {
            if (!SecretCrypto.IsEncrypted(config.ConfigJson))
            {
                throw new InvalidOperationException("小游戏支付配置必须加密");
            }

            var other = await db.Queryable<GamePaymentConfigEntity>().ClearFilter().SingleAsync(c =>
                c.ApplicationId == config.ApplicationId && c.PackageId == config.PackageId && c.PayChannel == config.PayChannel &&
                c.IsSandbox != config.IsSandbox && c.IsDeleted == false && c.IsEnabled == true);
            if (other != null)
            {
                using (var existing = JsonDocument.Parse(PaymentConfigCrypto.DecryptConfigJson(config.PayChannel, other.ConfigJson)))
                {
                    using (var incoming = JsonDocument.Parse(plain))
                    {
                        foreach (var field in new[] { "AppId", "AppSecret", "MessagePushToken", "MessagePushEncodingAesKey", "RequirePurchaseEnvelope" }) // c406-keep（C424 D10 微信小游戏原生凭据字段名）
                        {
                            if (!existing.RootElement.TryGetProperty(field, out var previousField) ||
                                !incoming.RootElement.TryGetProperty(field, out var nextField) ||
                                !JsonElement.DeepEquals(previousField, nextField))
                            {
                                throw new InvalidOperationException("小游戏两种环境必须使用相同登录和推送凭据");
                            }
                        }
                    }
                }
            }
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var previous = config.CurrentVersionId;
        var latest = await db.Queryable<GamePaymentConfigVersionEntity>().ClearFilter().Where(v => v.ConfigId == config.Id)
            .OrderByDescending(v => v.VersionNumber).FirstAsync();
        var number = checked((latest?.VersionNumber ?? 0) + 1);
        if (previous != null)
        {
            var current = await db.Queryable<GamePaymentConfigVersionEntity>().SingleAsync(v => v.Id == previous && v.ConfigId == config.Id &&
                                                                                                v.ApplicationId == config.ApplicationId && v.PackageId == config.PackageId && v.PayChannel == config.PayChannel &&
                                                                                                v.IsSandbox == config.IsSandbox && v.RevokedTime == null);
            if (current == null)
            {
                throw new InvalidOperationException("配置维度不可变，请新增配置");
            }

            if (current.Id != latest?.Id)
            {
                throw new InvalidOperationException("当前版本指针已失效");
            }

            if (await db.Updateable<GamePaymentConfigVersionEntity>().SetColumns(v => v.SupersededTime == now)
                    .Where(v => v.Id == previous && v.SupersededTime == null).ExecuteCommandAsync() != 1)
            {
                throw new InvalidOperationException("配置已被其他操作员更新");
            }
        }

        var version = new GamePaymentConfigVersionEntity
        {
            Id = SnowFlakeIdHelper.Instance.NextId(),
            ConfigId = config.Id, ApplicationId = config.ApplicationId, PackageId = config.PackageId,
            PayChannel = config.PayChannel, IsSandbox = config.IsSandbox, VersionNumber = number,
            AuthorizedChildPackageIdsJson = latest == null
                ? await CaptureEndpointChildrenAsync(db, config)
                : latest.AuthorizedChildPackageIdsJson,
            ConfigJson = config.ConfigJson, MerchantFingerprint = Fingerprint(config.PayChannel, plain), CreatedTime = now
        };
        await db.Insertable(version).ExecuteCommandAsync();
        var changed = await db.Updateable<GamePaymentConfigEntity>().SetColumns(c => c.CurrentVersionId == version.Id)
            .Where(c => c.Id == config.Id && c.CurrentVersionId == previous).ExecuteCommandAsync();
        if (changed != 1)
        {
            throw new InvalidOperationException("版本指针已变更");
        }

        config.CurrentVersionId = version.Id;
    }

    /// <summary>首次登记端点时固化有效的一层继承关系。普通凭据轮换不得扩大授权。</summary>
    private static async Task<string?> CaptureEndpointChildrenAsync(ISqlSugarClient db, GamePaymentConfigEntity config)
    {
        if (config.PayChannel is not ("apple" or "xsolla"))
        {
            return null;
        }

        var children = await db.Queryable<GameFrameX.Entity.Business.Game.App.GameAppPackageEntity>().ClearFilter()
            .Where(child => child.ApplicationId == config.ApplicationId && child.ParentPackageId == config.PackageId &&
                            child.PackageKind == PackageKindEnum.Derived && child.PlatformInheritanceMode == InheritanceModeEnum.Inherit &&
                            child.IsEnabled == true && child.IsDeleted == false &&
                            SqlFunc.Subqueryable<GameFrameX.Entity.Business.Game.App.GameAppPackageEntity>().Where(parent =>
                                parent.Id == config.PackageId && parent.ApplicationId == config.ApplicationId &&
                                parent.IsEnabled == true && parent.IsDeleted == false && parent.ParentPackageId == null &&
                                parent.PackageKind != PackageKindEnum.Derived && parent.PlatformInheritanceMode == InheritanceModeEnum.Override).Any() &&
                            !SqlFunc.Subqueryable<GamePaymentConfigEntity>().Where(own =>
                                own.PackageId == child.Id && own.IsDeleted == false).Any())
            .OrderBy(child => child.Id).Select(child => child.Id).ToListAsync();
        return JsonHelper.Serialize(children, JsonSerializerOptions.Default);
    }

    /// <summary>供已授权的维护事务使用。停用并清空当前指针，不改写或删除历史凭据。</summary>
    public static async Task RevokeAsync(ISqlSugarClient db, long applicationId, long configId, long versionId)
    {
        if (db.Ado.Transaction == null || applicationId <= 0 || configId <= 0 || versionId <= 0)
        {
            throw new InvalidOperationException("作废版本需要有效的应用和维护事务");
        }

        var config = await db.Queryable<GamePaymentConfigEntity>().ClearFilter().SingleAsync(c =>
            c.Id == configId && c.ApplicationId == applicationId);
        if (config == null)
        {
            throw new InvalidOperationException("支付配置不存在");
        }

        var version = await db.Queryable<GamePaymentConfigVersionEntity>().ClearFilter().SingleAsync(v =>
            v.Id == versionId && v.ApplicationId == applicationId && v.ConfigId == configId && v.RevokedTime == null);
        if (version == null)
        {
            throw new InvalidOperationException("版本已失效");
        }

        // 保守地保留全部尚未关单及已付原单的查询、退款与发货能力。
        if (await db.Queryable<GamePlayerOrderEntity>().ClearFilter().AnyAsync(o => o.PaymentConfigVersionId == versionId &&
                                                                                    o.Status != GamePlayerOrderStatusEnum.Voided && o.Status != GamePlayerOrderStatusEnum.Refunded))
        {
            throw new InvalidOperationException("仍有订单使用该支付版本");
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (config.CurrentVersionId == versionId)
        {
            var changed = await db.Updateable<GamePaymentConfigEntity>()
                .SetColumns(c => new GamePaymentConfigEntity { CurrentVersionId = null, IsEnabled = false })
                .Where(c => c.Id == configId && c.ApplicationId == applicationId && c.CurrentVersionId == versionId)
                .ExecuteCommandAsync();
            if (changed != 1)
            {
                throw new InvalidOperationException("版本指针已变更");
            }
        }

        var superseded = version.SupersededTime ?? now;
        var revoked = await db.Updateable<GamePaymentConfigVersionEntity>()
            .SetColumns(v => new GamePaymentConfigVersionEntity { RevokedTime = now, SupersededTime = superseded })
            .Where(v => v.Id == versionId && v.ConfigId == configId && v.RevokedTime == null).ExecuteCommandAsync();
        if (revoked != 1)
        {
            throw new InvalidOperationException("版本已失效");
        }
    }
}