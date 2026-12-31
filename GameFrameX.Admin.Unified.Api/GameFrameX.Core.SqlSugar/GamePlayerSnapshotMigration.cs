using System.Data;
using System.Text;
using System.Text.Json;
using SqlSugar;

namespace GameFrameX.Core.SqlSugar;

// TODO(GamePlayerMigration): 所有主库完成版本 1 且旧快照不再写入或恢复后，移除此类及启动调用。保留履约共用的 GamePlayerOrderSnapshotDigest。
/// <summary>在主库初始化的同一事务中迁移历史订单和运营操作。迁移记录与数据一起提交，避免每次启动扫描全表。</summary>
public static class GamePlayerSnapshotMigration
{
    public static void Apply(ISqlSugarClient database)
    {
        if (database.CurrentConnectionConfig.DbType != global::SqlSugar.DbType.PostgreSQL)
        {
            return;
        }

        if (database.Ado.Transaction == null)
        {
            throw new InvalidOperationException("角色快照迁移必须在初始化事务内执行");
        }

        // TODO(GamePlayerMigration): 所有宿主停用此迁移且回滚窗口结束后，确认无其他版本使用再清理 game_player_schema_migration 表。
        database.Ado.ExecuteCommand(@"CREATE TABLE IF NOT EXISTS game_player_schema_migration
            (version integer PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP)");
        if (database.Ado.ExecuteCommand("INSERT INTO game_player_schema_migration (version) VALUES (1) ON CONFLICT DO NOTHING") == 0)
        {
            return;
        }

        // 源库主键按数值分页。只改权威模型中的顶层字段，正文、嵌套对象和第三方参数逐字保留。
        Migrate(database, true);
        Migrate(database, false);
    }

    private static void Migrate(ISqlSugarClient database, bool orders)
    {
        const string orderQuery = @"SELECT id, content, grant_digest FROM game_player_order_entity
            WHERE id > @cursor AND content IS NOT NULL AND content <> '' ORDER BY id LIMIT 512";
        const string operationQuery = @"SELECT id, snapshot_json, route FROM operations_parent_mutation_entity
            WHERE id > @cursor AND route ~* '^/?api/game(role|player)/' ORDER BY id LIMIT 512";
        long cursor = long.MinValue;
        while (true)
        {
            using (var batch = database.Ado.GetDataTable(orders ? orderQuery : operationQuery, new SugarParameter("@cursor", cursor)))
            {
                if (batch.Rows.Count == 0)
                {
                    return;
                }

                foreach (DataRow row in batch.Rows)
                {
                    cursor = (long)row[0];
                    var original = row[1].ToString()!;
                    var updated = RenameField(original, orders, cursor);
                    if (orders)
                    {
                        if (original == updated)
                        {
                            continue;
                        }

                        var digest = row[2] as string;
                        if (GamePlayerOrderSnapshotDigest.IsVerified(original, digest))
                        {
                            digest = GamePlayerOrderSnapshotDigest.Compute(updated);
                        }
                        else if (GamePlayerOrderSnapshotDigest.IsVerified(updated, digest))
                        {
                            // 原本未受信的记录不能因为改名而恰好变成有效记录。
                            throw new InvalidOperationException($"订单 {cursor} 的历史来源证明冲突");
                        }

                        database.Ado.ExecuteCommand(@"UPDATE game_player_order_entity SET content = @content, grant_digest = @digest WHERE id = @identifier",
                            new SugarParameter("@content", updated), new SugarParameter("@digest", digest), new SugarParameter("@identifier", cursor));
                    }
                    else
                    {
                        var route = (string)row[2];
                        var updatedRoute = route.Replace("/gameRole/", "/gamePlayer/", StringComparison.OrdinalIgnoreCase);
                        if (original != updated || route != updatedRoute)
                        {
                            database.Ado.ExecuteCommand(@"UPDATE operations_parent_mutation_entity SET snapshot_json = @content, route = @route WHERE id = @identifier",
                                new SugarParameter("@content", updated), new SugarParameter("@route", updatedRoute), new SugarParameter("@identifier", cursor));
                        }
                    }
                }
            }
        }
    }

    private static string RenameField(string original, bool order, long identifier)
    {
        if (!original.Contains("role", StringComparison.OrdinalIgnoreCase) && !original.Contains("\\u", StringComparison.Ordinal))
        {
            return original;
        }

        var bytes = Encoding.UTF8.GetBytes(original);
        var reader = new Utf8JsonReader(bytes);
        var offset = -1;
        var end = 0;
        string? replacement = null;
        var matches = 0;
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1)
            {
                continue;
            }

            var key = reader.GetString()!;
            var normalized = key.Replace("_", string.Empty, StringComparison.Ordinal);
            if (normalized.Equals(order ? "PlayerId" : "Player", StringComparison.OrdinalIgnoreCase))
            {
                matches++;
            }
            else if (normalized.Equals(order ? "RoleId" : "Role", StringComparison.OrdinalIgnoreCase))
            {
                matches++;
                replacement = order ? (key.Contains('_') ? "player_id" : char.IsLower(key[0]) ? "playerId" : "PlayerId")
                    : char.IsLower(key[0]) ? "player" : "Player";
                offset = checked((int)reader.TokenStartIndex + 1);
                end = offset + reader.ValueSpan.Length;
            }
        }

        if (replacement == null)
        {
            return original;
        }
        if (matches != 1)
        {
            throw new InvalidOperationException($"历史快照 {identifier} 同时含多个角色标识，无法安全迁移");
        }

        return Encoding.UTF8.GetString(bytes, 0, offset) + replacement + Encoding.UTF8.GetString(bytes, end, bytes.Length - end);
    }
}
