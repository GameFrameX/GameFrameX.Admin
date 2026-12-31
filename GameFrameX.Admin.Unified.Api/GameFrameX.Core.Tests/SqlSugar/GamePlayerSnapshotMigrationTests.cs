using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

// TODO(GamePlayerMigration): 随历史快照迁移移除此测试类，保留常规履约摘要验证。
public sealed class GamePlayerSnapshotMigrationTests
{
    private const string Snapshot = "{ \"RoleId\":42, \"RewardsItem\":[{\"Id\":7,\"Count\":2}], \"Note\":\"角色 RoleId\", \"nested\":{\"RoleId\":11}}";

    [Fact]
    public void UpgradePreservesFulfillmentTrustAndPendingOperations()
    {
        using (var database = PostgresTestDatabase.CreateRequired())
        using (var connection = new SqlSugarClient(database.BuildDbConfig("main", false)))
        {
            Seed(connection);
            var digest = FulfillmentItems.CanonicalDigest(Snapshot);
            connection.Ado.ExecuteCommand(@"INSERT INTO game_player_order_entity VALUES (1,@content,@digest),
                (2,@content,'v2:invalid'), (3,'{""roleId"":""42""}',NULL), (4,'{""role_id"":42}','legacy'),
                (5,'{""PlayerId"":99}', 'unchanged')", new SugarParameter("@content", Snapshot), new SugarParameter("@digest", digest));
            connection.Ado.ExecuteCommand(@"INSERT INTO operations_parent_mutation_entity VALUES
                (1,'api/gameRole/sync','{""Role"":{""Id"":42},""Request"":{""PlayerId"":42}}',false),
                (2,'api/gameRole/updateToSandBox','{""role"":{""Id"":43}}',true),
                (3,'api/role/update','{""Role"":1}',false)");

            Upgrade(connection);
            Upgrade(connection);
            var order = Read(connection, 1);
            Assert.Equal(Snapshot.Replace("\"RoleId\":42", "\"PlayerId\":42"), order.Content);
            Assert.Equal(7, Assert.Single(FulfillmentItems.Read(order)).Id);
            Assert.NotEqual(digest, order.GrantDigest);
            var invalid = Read(connection, 2);
            Assert.Equal(order.Content, invalid.Content);
            Assert.Equal("v2:invalid", invalid.GrantDigest);
            Assert.False(FulfillmentItems.IsVerified(invalid));
            Assert.Throws<FulfillmentException>(() => FulfillmentItems.Read(invalid));
            Assert.Equal("{\"playerId\":\"42\"}", Read(connection, 3).Content);
            Assert.Equal("{\"player_id\":42}", Read(connection, 4).Content);
            Assert.Equal("unchanged", Read(connection, 5).GrantDigest);
            Assert.Equal("{\"Player\":{\"Id\":42},\"Request\":{\"PlayerId\":42}}", connection.Ado.GetString(
                "SELECT snapshot_json FROM operations_parent_mutation_entity WHERE route='api/gamePlayer/sync' AND NOT completed"));
            Assert.Equal("{\"player\":{\"Id\":43}}", connection.Ado.GetString(
                "SELECT snapshot_json FROM operations_parent_mutation_entity WHERE route='api/gamePlayer/updateToSandBox' AND completed"));
            Assert.Equal("{\"Role\":1}", connection.Ado.GetString("SELECT snapshot_json FROM operations_parent_mutation_entity WHERE id=3"));
        }
    }

    [Fact]
    public void ConflictingKeysRollBackAndAllowCorrectedRetry()
    {
        using (var database = PostgresTestDatabase.CreateRequired())
        using (var connection = new SqlSugarClient(database.BuildDbConfig("main", false)))
        {
            Seed(connection);
            connection.Ado.ExecuteCommand(@"INSERT INTO game_player_order_entity VALUES
                (1,'{""RoleId"":42}',NULL), (2,'{""RoleId"":42,""playerId"":43}',NULL)");
            Assert.Throws<InvalidOperationException>(() => Upgrade(connection));
            Assert.Equal("{\"RoleId\":42}", Read(connection, 1).Content);
            connection.Ado.ExecuteCommand("DELETE FROM game_player_order_entity WHERE id=2");
            Upgrade(connection);
            Assert.Equal("{\"PlayerId\":42}", Read(connection, 1).Content);
        }
    }

    private static void Seed(ISqlSugarClient connection)
    {
        connection.Ado.ExecuteCommand(@"CREATE TABLE game_player_order_entity (id bigint PRIMARY KEY, content text, grant_digest text);
            CREATE TABLE operations_parent_mutation_entity (id bigint PRIMARY KEY, route text, snapshot_json text, completed boolean)");
    }

    private static GamePlayerOrderEntity Read(ISqlSugarClient connection, long identifier)
    {
        using (var table = connection.Ado.GetDataTable("SELECT content, grant_digest FROM game_player_order_entity WHERE id=@identifier",
                   new SugarParameter("@identifier", identifier)))
        {
            return new GamePlayerOrderEntity { Content = (string)table.Rows[0][0], GrantDigest = table.Rows[0][1].ToString()! };
        }
    }

    private static void Upgrade(ISqlSugarClient connection)
    {
        connection.Ado.BeginTran();
        try
        {
            GamePlayerSnapshotMigration.Apply(connection);
            connection.Ado.CommitTran();
        }
        catch
        {
            connection.Ado.RollbackTran();
            throw;
        }
    }
}
