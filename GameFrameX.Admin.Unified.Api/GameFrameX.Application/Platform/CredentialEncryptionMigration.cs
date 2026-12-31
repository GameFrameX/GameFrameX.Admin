using System.Data;
using System.Linq.Expressions;
using System.Text.Json.Nodes;
using GameFrameX.Advertisement.Abstract;
using GameFrameX.Core.Service.Business;
using GameFrameX.Core.Service.Business.ObjectStorage;
using GameFrameX.Entity.Base;
using GameFrameX.Entity.Business.ClientApiConfig;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.ObjectStorage;
using GameFrameX.Entity.System;
using GameFrameX.Payment.Abstract;
using SqlSugar;

namespace GameFrameX.Application.Platform;

/// <summary>维护窗口内显式执行。逐批核对凭证，所有表在同一事务内提交，失败不记录凭证内容。</summary>
public static class CredentialEncryptionMigration
{
    public static int Run(ISqlSugarClient database, bool apply)
    {
        if (database.CurrentConnectionConfig.DbType != global::SqlSugar.DbType.PostgreSQL ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable)))
        {
            throw new InvalidOperationException("凭证迁移需要 PostgreSQL 和业务凭证加密密钥。");
        }

        var changed = 0;
        database.Ado.BeginTran(IsolationLevel.Serializable);
        try
        {
            Transform<AppSignatureKeyEntity>(row => row.Secret, row => row.Secret = Protect(row.Secret)!);
            Transform<SessionKeyEntity>(row => row.Secret, row => row.Secret = Protect(row.Secret)!);
            Transform<GameLoginTicketKeyEntity>(row => row.PrivateKeyPem, row => row.PrivateKeyPem = Protect(row.PrivateKeyPem)!);
            Transform<ClientApiPolicyEntity>(row => row.SigningKey, row => row.SigningKey = Protect(row.SigningKey)!);
            Transform<GameAppOpenAccessEntity>(row => row.AccessSecret, row => row.AccessSecret = Protect(row.AccessSecret)!);
            Transform<SystemOpenAccessEntity>(row => row.AccessSecret, row => row.AccessSecret = Protect(row.AccessSecret)!);
            Transform<SystemEmailProviderEntity>(row => new { row.UserName, row.Password, row.SecretId, row.SecretKey }, row =>
            {
                row.UserName = Protect(row.UserName);
                row.Password = Protect(row.Password);
                row.SecretId = Protect(row.SecretId);
                row.SecretKey = Protect(row.SecretKey);
            });
            Transform<AdvertisementCallbackConfigEntity>(row => new { row.SigningSecret, row.VerificationKeys, row.ConfigJson }, row =>
            {
                if (new AdvertisementCallbackConfigSchemaProvider().GetSchema(row.Provider) == null)
                {
                    throw new InvalidOperationException("无法识别广告渠道，迁移已中止。");
                }
                row.SigningSecret = Protect(row.SigningSecret)!;
                row.VerificationKeys = Protect(row.VerificationKeys)!;
                row.ConfigJson = ProtectConfiguration(row.Provider, row.ConfigJson,
                    AdvertisementCallbackConfigCrypto.EncryptConfigJson, AdvertisementCallbackConfigCrypto.DecryptConfigJson);
            });
            Transform<ObjectStorageConfigEntity>(row => row.ConfigJson, row =>
            {
                if (!GameFrameX.ObjectStorage.Abstract.ObjectStorageProviderRegistry.TryGet(row.Provider, out _))
                {
                    throw new InvalidOperationException("无法识别对象存储渠道，迁移已中止。");
                }
                row.ConfigJson = ProtectConfiguration(row.Provider, row.ConfigJson,
                    ObjectStorageConfigCrypto.EncryptConfigJson, ObjectStorageConfigCrypto.DecryptConfigJson);
            });
            Transform<GamePaymentConfigEntity>(row => row.ConfigJson, row => row.ConfigJson = ProtectPayment(row.PayChannel, row.ConfigJson));
            Transform<GamePaymentConfigVersionEntity>(row => row.ConfigJson, row => row.ConfigJson = ProtectPayment(row.PayChannel, row.ConfigJson));
            if (apply)
            {
                database.Ado.CommitTran();
            }
            else
            {
                database.Ado.RollbackTran();
            }
            return changed;
        }
        catch
        {
            database.Ado.RollbackTran();
            throw;
        }

        void Transform<TEntity>(Expression<Func<TEntity, object>> columns, Action<TEntity> transform) where TEntity : EntityBasic, new()
        {
            var snapshot = columns.Compile();
            long? lastIdentifier = null;
            while (true)
            {
                var query = database.Queryable<TEntity>().ClearFilter();
                if (lastIdentifier.HasValue)
                {
                    var previous = lastIdentifier.Value;
                    query = query.Where(row => row.Id > previous);
                }
                var rows = query.OrderBy(row => row.Id).Take(200).ToList();
                if (rows.Count == 0)
                {
                    break;
                }
                foreach (var row in rows)
                {
                    var before = snapshot(row);
                    transform(row);
                    if (!Equals(before, snapshot(row)))
                    {
                        if (apply && database.Updateable(row).UpdateColumns(columns).ExecuteCommand() != 1)
                        {
                            throw new InvalidOperationException("凭证迁移未能唯一更新目标记录。");
                        }
                        changed++;
                    }
                }
                lastIdentifier = rows[^1].Id;
            }
        }
    }

    private static string? Protect(string? value)
    {
        var encrypted = SecretCrypto.Encrypt(value);
        var plain = SecretCrypto.Decrypt(encrypted);
        if (!SecretCrypto.IsEncrypted(value) && plain != value)
        {
            throw new InvalidOperationException("凭证回读校验失败。");
        }
        return encrypted;
    }

    private static string ProtectPayment(string channel, string json)
    {
        if (string.Equals(channel, "wechatminigame", StringComparison.OrdinalIgnoreCase))
        {
            return Protect(json)!;
        }
        if (PaymentChannelRegistry.GetOptionType(channel) == null)
        {
            throw new InvalidOperationException("无法识别支付渠道，迁移已中止。");
        }
        return ProtectConfiguration(channel, json, PaymentConfigCrypto.EncryptConfigJson, PaymentConfigCrypto.DecryptConfigJson);
    }

    private static string ProtectConfiguration(string provider, string json, Func<string, string, string> encrypt, Func<string, string, string> decrypt)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return json;
        }
        var original = JsonNode.Parse(decrypt(provider, json))?.AsObject() ?? throw new InvalidOperationException("配置为空。");
        var result = encrypt(provider, json);
        if (!JsonNode.DeepEquals(original, JsonNode.Parse(decrypt(provider, result))))
        {
            throw new InvalidOperationException("配置回读校验失败。");
        }
        return JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(result)) ? json : result;
    }
}
