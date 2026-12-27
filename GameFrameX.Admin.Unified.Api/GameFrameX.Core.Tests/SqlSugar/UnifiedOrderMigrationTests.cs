using System.Text.Json;
using System.Text.Json.Nodes;
using GameFrameX.Client.Api.GameOrder.Fulfillment;
using GameFrameX.Client.Api.GameOrder.Services;
using GameFrameX.Entity.Business.Game;
using Npgsql;

namespace GameFrameX.Core.Tests.SqlSugar;

/// <summary>直接运行交付的 PostgreSQL 迁移，验证失败时业务表、归档和关联都保持原状。</summary>
public sealed class UnifiedOrderMigrationTests
{
    [SkippableTheory]
    [InlineData("INSERT INTO game_purchase_order_channel_transaction_entity SELECT application_id,id,environment,channel,merchant_scope,'txn11',public_order_id,amount_minor,currency,'confirmed' FROM game_purchase_order_entity WHERE id=101", "已确认流水")]
    [InlineData("INSERT INTO game_order_fulfillment_entity(application_id,order_id,idempotency_key,status,dispatch_protocol) VALUES(1,12,'purchase:1:PO12',2,'purchase-order-v1')", "公共账本状态")]
    [InlineData("UPDATE game_purchase_order_fulfillment_entity SET state='settled' WHERE purchase_order_id=102", "公共账本状态")]
    [InlineData("UPDATE game_purchase_order_fulfillment_entity SET receipt_id='wrong' WHERE purchase_order_id=103", "公共账本状态")]
    [InlineData("UPDATE game_order_fulfillment_entity SET receiver_receipt='{}' WHERE order_id=13", "公共账本状态")]
    [InlineData("UPDATE game_purchase_order_fulfillment_entity SET last_ack_json=(SELECT receipt_json FROM game_purchase_order_entity WHERE id=103) WHERE purchase_order_id=102", "成功回执")]
    [InlineData("UPDATE game_purchase_order_entity SET grant_digest='wrong' WHERE id=103", "公共账本状态")]
    [InlineData("UPDATE game_order_entity SET pay_channel='other', order_id='PO261225'||repeat('A',22) WHERE id=14; DELETE FROM game_purchase_order_entity WHERE id=104", "订单孤儿")]
    [InlineData("DELETE FROM game_purchase_order_entity WHERE id=104", "订单孤儿")]
    [InlineData("UPDATE game_purchase_order_entity SET qualification_key='conflict'", "ux_game_purchase_order_qualification")]
    public void ContradictionRollsBackEntireUpgrade(string mutation, string expected)
    {
        Exercise(connection =>
        {
            Execute(connection, mutation);
            var failure = Assert.Throws<PostgresException>(() => Execute(connection, ReadScript("scripts", "unify-game-orders.sql")));
            Assert.Contains(expected, failure.MessageText);
            AssertRolledBack(connection);
        });
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreservesReceiptAndOrdinaryReportAndAllowsRecoverablePaidOrder(bool missingIntent)
    {
        Exercise(connection =>
        {
            if (missingIntent)
            {
                Execute(connection, "DELETE FROM game_purchase_order_fulfillment_entity WHERE purchase_order_id=102");
            }
            else
            {
                Execute(connection, "UPDATE game_purchase_order_fulfillment_entity SET state='awaitingReceipt', last_ack_json='Bad Gateway' WHERE purchase_order_id=102");
            }
            Execute(connection, ReadScript("scripts", "unify-game-orders.sql"));
            Assert.Equal("PO-ordinary-8004", Scalar(connection, "SELECT order_id FROM game_order_entity WHERE id=101 AND is_direct_purchase=false AND report_key=order_id"));
            Assert.Equal("12", Scalar(connection, "SELECT t.purchase_order_id FROM game_purchase_order_channel_transaction_entity t JOIN game_order_entity g ON g.id=t.purchase_order_id WHERE g.status=2 AND g.is_direct_purchase AND g.fulfillment_key='purchase:1:PO12'"));
            Assert.Equal(missingIntent ? "0" : "1", Scalar(connection, "SELECT count(*) FROM game_purchase_order_fulfillment_entity WHERE purchase_order_id=12"));
            Assert.Equal("receipt", Scalar(connection, "SELECT g.receipt_id FROM game_order_entity g JOIN game_order_fulfillment_entity l ON g.id=l.order_id JOIN game_purchase_order_fulfillment_entity f ON g.id=f.purchase_order_id WHERE g.id=13 AND g.status=7 AND f.state='settled' AND g.receipt_json=l.receiver_receipt AND f.last_ack_json=g.receipt_json"));
            // 通用订单行只保留 status：三维状态列与投影约束不再落地，协议版本列改为直连标记，直连行以 is_direct_purchase 识别。
            Assert.Equal("0", Scalar(connection, "SELECT count(*) FROM information_schema.columns WHERE table_name='game_order_entity' AND column_name IN ('payment_state','delivery_state','refund_state','protocol_version')"));
            Assert.Equal("0", Scalar(connection, "SELECT count(*) FROM pg_constraint WHERE conrelid=to_regclass('game_order_entity') AND conname='ck_order_projection'"));
            Assert.Equal("4", Scalar(connection, "SELECT count(*) FROM game_order_entity WHERE is_direct_purchase"));
        });
    }

    private static void AssertRolledBack(NpgsqlConnection connection)
    {
        Execute(connection, "ROLLBACK");
        Assert.Equal("original", Scalar(connection, "SELECT 'original' WHERE to_regclass('order_migration_archive.game_purchase_order_entity') IS NULL AND to_regclass('game_purchase_order_entity') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name='game_order_entity' AND column_name='payment_state') AND EXISTS (SELECT 1 FROM game_purchase_order_fulfillment_entity WHERE purchase_order_id=102)"));
    }

    public static IEnumerable<object?[]> ReceiptVariants()
    {
        var required = new[] { "schemaVersion", "code", "fulfillmentKey", "orderId", "granted", "final",
            "receiptId", "entitlementRevision", "grantDigest", "committedAt" };
        foreach (var name in required)
        {
            yield return new object?[] { name, null, false, null };
            yield return new object?[] { name, "null", false, null };
            yield return new object?[] { name, "{}", false, nameof(JsonException) };
            yield return new object?[] { name, "null", true, nameof(JsonException) };
        }
        foreach (var token in new[] { "0", "00", "-1", "+1", " 1", "1 ", "1.0", "１", "", "9223372036854775807",
                     "0009223372036854775807", "009223372036854775808", "00000000000000000000000000000000001" })
        {
            yield return new object?[] { "entitlementRevision", JsonSerializer.Serialize(token), false, null };
        }
        foreach (var token in new[] { "0", "-1", "-9223372036854775808", "9223372036854775807", "9223372036854775808",
                     "\"101\"", "1e2", "101.0", "1" })
        {
            yield return new object?[] { "committedAt", token, false, null };
        }
        foreach (var token in new[] { "-0", "1", "2", "0.0", "0e0", "-2147483648", "2147483648" })
        {
            yield return new object?[] { "code", token, false, null };
        }
    }

    /// <summary>同步三处原文，避免关联校验掩盖协议差异。所有输入均由真实解码器及投递器裁定。</summary>
    [SkippableTheory]
    [InlineData("granted", "false", true, "JsonException")]
    [InlineData("code", "\"0\"", false, "JsonException")]
    [InlineData("entitlementRevision", "\"9223372036854775808\"", false, "Review")]
    [InlineData("entitlementRevision", "\"01\"", false, "Settle")]
    [InlineData("", null, false, "Settle")]
    [InlineData("schemaVersion", "1e0", false, "JsonException")]
    [InlineData("schemaVersion", "\"1\"", false, "JsonException")]
    [InlineData("schemaVersion", "2", false, "Review")]
    [InlineData("final", "false", false, "Review")]
    [InlineData("granted", "\"true\"", false, "JsonException")]
    [InlineData("orderId", "\"PO12\"", false, "Review")]
    [InlineData("fulfillmentKey", "\"other\"", false, "Review")]
    [InlineData("grantDigest", "\"wrong\"", false, "Review")]
    [InlineData("receiptId", "\"\"", false, "Review")]
    [InlineData("entitlementRevision", "1", false, "JsonException")]
    [InlineData("message", "\"ok\"", false, "Settle")]
    [InlineData("message", "null", false, "Settle")]
    [InlineData("message", "1", false, "JsonException")]
    [InlineData("Code", "0", false, "JsonException")]
    [InlineData("unknown", "true", false, "JsonException")]
    [InlineData("granted", "true", true, "JsonException")]
    [MemberData(nameof(ReceiptVariants))]
    public void SettlementMatchesRuntime(string field, string? token, bool duplicate, string? expected)
    {
        Exercise(connection =>
        {
            var original = Scalar(connection, "SELECT receipt_json FROM game_purchase_order_entity WHERE id=103")!;
            var receipt = JsonNode.Parse(original)!.AsObject();
            var revision = "1";
            var body = original;
            if (duplicate)
            {
                body = "{" + JsonSerializer.Serialize(field) + ":" + token + "," + original[1..];
            }
            else if (field.Length > 0)
            {
                if (token == null)
                {
                    receipt.Remove(field);
                }
                else
                {
                    receipt[field] = JsonNode.Parse(token);
                    if (field == "entitlementRevision" && receipt[field]?.GetValueKind() == JsonValueKind.String)
                    {
                        revision = receipt[field]!.GetValue<string>();
                    }
                }
                body = receipt.ToJsonString();
            }

            string verdict;
            try
            {
                var response = new PurchaseOrderFulfillResponse
                {
                    TransportSucceeded = true, HttpStatus = 200,
                    Ack = PurchaseOrderFulfillmentProtocol.ReadAcknowledgement(body)
                };
                verdict = PurchaseOrderFulfillmentDispatcher.Classify(response,
                    new GamePurchaseOrderFulfillmentEntity { FulfillmentKey = "purchase:1:PO13" },
                    new GameOrderEntity { OrderId = "PO13", GrantDigest = "digest" }).ToString();
            }
            catch (JsonException)
            {
                verdict = nameof(JsonException);
            }
            if (expected != null)
            {
                Assert.Equal(expected, verdict);
            }
            using (var command = new NpgsqlCommand(@"
                UPDATE game_purchase_order_entity SET receipt_json=@body, entitlement_revision=@revision WHERE id=103;
                UPDATE game_purchase_order_fulfillment_entity SET last_ack_json=@body, entitlement_revision=@revision WHERE purchase_order_id=103;
                UPDATE game_order_fulfillment_entity SET receiver_receipt=@body WHERE order_id=13;
                ", connection))
            {
                command.Parameters.AddWithValue("body", body);
                command.Parameters.AddWithValue("revision", revision);
                Assert.Equal(3, command.ExecuteNonQuery());
            }
            var script = ReadScript("scripts", "unify-game-orders.sql");
            if (verdict == nameof(PurchaseOrderFulfillmentDispatcher.Verdict.Settle))
            {
                Execute(connection, script);
                Assert.Equal(body, Scalar(connection, "SELECT g.receipt_json FROM game_order_entity g JOIN game_purchase_order_fulfillment_entity f ON f.purchase_order_id=g.id JOIN game_order_fulfillment_entity l ON l.order_id=g.id WHERE g.id=13 AND g.status=7 AND g.receipt_json=f.last_ack_json AND g.receipt_json=l.receiver_receipt AND g.entitlement_revision=f.entitlement_revision AND to_regclass('order_migration_archive.game_purchase_order_entity') IS NOT NULL"));
                Assert.Equal(revision, Scalar(connection, "SELECT entitlement_revision FROM game_order_entity WHERE id=13"));
            }
            else
            {
                var failure = Assert.Throws<PostgresException>(() => Execute(connection, script));
                Assert.Equal(PostgresErrorCodes.RaiseException, failure.SqlState);
                Assert.Contains("回执或公共账本状态不一致", failure.MessageText);
                AssertRolledBack(connection);
                Assert.Equal(body, Scalar(connection, "SELECT p.receipt_json FROM game_purchase_order_entity p JOIN game_purchase_order_fulfillment_entity f ON f.purchase_order_id=p.id JOIN game_order_fulfillment_entity l ON l.order_id=p.game_order_id WHERE p.id=103 AND p.receipt_json=f.last_ack_json AND p.receipt_json=l.receiver_receipt"));
            }
        });
    }

    private static void Exercise(Action<NpgsqlConnection> verify)
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var database, out var reason, "order_test"), reason);
        using (var owned = database!)
        using (var connection = new NpgsqlConnection(owned.ConnectionString))
        {
            connection.Open();
            Execute(connection, ReadScript("GameFrameX.Core.Tests/SqlSugar", "unified-order-fixture.sql"));
            verify(connection);
        }
    }

    private static string ReadScript(string folder, string name)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            var file = Path.Combine(directory.FullName, folder, name);
            if (File.Exists(file))
            {
                return File.ReadAllText(file);
            }
        }
        throw new FileNotFoundException(name);
    }

    private static void Execute(NpgsqlConnection connection, string sql)
    {
        using (var command = new NpgsqlCommand(sql, connection))
        {
            command.ExecuteNonQuery();
        }
    }

    private static string? Scalar(NpgsqlConnection connection, string sql)
    {
        using (var command = new NpgsqlCommand(sql, connection))
        {
            return command.ExecuteScalar()?.ToString();
        }
    }
}
