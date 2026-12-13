using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Log;
using SqlSugar;

namespace GameFrameX.Application.OwnershipMigration;

/// <summary>平台维护命令导入逐单历史累充证据。双人分别对同一清单原始字节签名，证据文件内容与签名内的 SHA-256 绑定。</summary>
public static class PurchaseCreditEvidenceImport
{
    /// <summary>清单中的 Id 均为原库主键；Credited 明确区分已入账和未入账，不能缺省。</summary>
    public sealed record Manifest(long ApplicationId, long OrderId, long RoleId, uint Amount, long ExtractorId, long ReviewerId,
        string EvidenceType, string EvidenceSha256, bool? Credited);

    /// <summary>维护账号通过受保护的部署环境指定两把受信公钥。清单、原始证据和签名文件均位于本机维护目录。</summary>
    public static void Run(ISqlSugarClient db, string? directory, long applicationId)
    {
        if (db.CurrentConnectionConfig.DbType != DbType.PostgreSQL || string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
            throw new InvalidDataException("逐单证据导入需要 PostgreSQL 维护连接与绝对目录");
        var raw = File.ReadAllBytes(Path.Combine(directory, "manifest.json"));
        var entry = JsonSerializer.Deserialize<Manifest>(raw) ?? throw new InvalidDataException("证据清单为空");
        if (entry.ApplicationId != applicationId || entry.OrderId <= 0 || entry.RoleId <= 0 || entry.Credited == null
            || entry.ExtractorId <= 0 || entry.ReviewerId <= 0 || entry.ExtractorId == entry.ReviewerId
            || entry.EvidenceType is not ("backup" or "wal" or "audit"))
            throw new InvalidDataException("逐单证据缺少有效归属、来源、核验人或入账结论");
        using var source = File.OpenRead(Path.Combine(directory, "evidence.bin"));
        using var hash = SHA256.Create();
        if (source.Length == 0 || !string.Equals(Convert.ToHexString(hash.ComputeHash(source)), entry.EvidenceSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("证据摘要不匹配");
        var first = Verify("EXTRACTOR", entry.ExtractorId);
        var second = Verify("REVIEWER", entry.ReviewerId);
        if (first.SequenceEqual(second)) throw new InvalidDataException("提取与独立核验须使用不同签名密钥");

        // 证据只追加到原单，并在相同事务写入平台审计。导入本身不发送物品、不改累充。
        db.Ado.BeginTran();
        try
        {
            var order = db.Queryable<GameOrderEntity>().Where(row => row.Id == entry.OrderId && row.ApplicationId == applicationId)
                .TranLock(DbLockType.Wait).First();
            var ledger = db.Queryable<GameOrderFulfillmentEntity>().Where(row => row.ApplicationId == applicationId && row.OrderId == entry.OrderId
                && row.Type == FulfillmentTypeEnum.Purchase).TranLock(DbLockType.Wait).Single();
            if (order == null || ledger == null || ledger.DispatchProtocol is not ("legacy" or "legacy-review" or "keyed-review")
                || ledger.DispatchProtocol == "legacy" && order.Status == OrderStatusEnum.NotShipped && entry.Credited == true
                || order.Amount != entry.Amount || ledger.Amount != entry.Amount || !long.TryParse(order.RoleId, out var role) || role != entry.RoleId
                || ledger.RoleId != order.RoleId || ledger.AreaId != order.AreaId || ledger.AccountId != order.AccountId)
                throw new InvalidDataException("证据与历史采购快照不匹配");
            var document = Encoding.UTF8.GetString(raw);
            if (ledger.RechargeEvidence != null)
            {
                if (ledger.RechargeEvidence != document || ledger.HistoricalCredit != entry.Credited) throw new InvalidDataException("已有相冲突的逐单证据");
            }
            else
            {
                if (ledger.Status is not (FulfillmentStatusEnum.AwaitingConfirmation or FulfillmentStatusEnum.GrantConfirmed))
                    throw new InvalidDataException("只能为隔离采购导入凭据");
                db.Updateable<GameOrderFulfillmentEntity>().SetColumns(row => new GameOrderFulfillmentEntity
                    { HistoricalCredit = entry.Credited, RechargeEvidence = document }).Where(row => row.Id == ledger.Id).ExecuteCommand();
                db.Insertable(new SystemLogOperationEntity {
                    Id = SnowFlakeIdHelper.Instance.NextId(),
                    EventScope = "Global", ControllerName = "PurchaseEvidence", ActionName = "Import", DisplayTitle = "导入历史采购逐单凭证",
                    CreatedId = entry.ReviewerId, LogDateTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), Message = document
                }).ExecuteCommand();
            }
            db.Ado.CommitTran();
        }
        catch { db.Ado.RollbackTran(); throw; }

        byte[] Verify(string signer, long id)
        {
            var prefix = "GFX_FULFILLMENT_EVIDENCE_" + signer;
            var pem = Environment.GetEnvironmentVariable(prefix + "_PUBLIC_KEY");
            if (!long.TryParse(Environment.GetEnvironmentVariable(prefix + "_ID"), out var trusted) || trusted != id
                || string.IsNullOrWhiteSpace(pem) || !Path.IsPathFullyQualified(pem))
                throw new InvalidDataException("平台未授权该证据签名人");
            using var rsa = RSA.Create();
            rsa.ImportFromPem(File.ReadAllText(pem));
            var signature = File.ReadAllBytes(Path.Combine(directory, signer.ToLowerInvariant() + ".sig"));
            if (rsa.KeySize < 2048 || !rsa.VerifyData(raw, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
                throw new InvalidDataException("逐单证据签名无效");
            return rsa.ExportSubjectPublicKeyInfo();
        }
    }
}
