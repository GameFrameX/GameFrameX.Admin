using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Core.SqlSugar;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

public sealed class GamePlayerSchemaMigrationTests
{
    // TODO(GamePlayerMigration): 随表结构迁移移除此用例，菜单授权测试独立保留。
    [Fact]
    public void UpgradePreservesReferencesAndQuotaAcrossRestarts()
    {
        using (var database = PostgresTestDatabase.CreateRequired())
        using (var connection = new SqlSugarClient(database.BuildDbConfig("main", false)))
        {
            connection.Ado.ExecuteCommand(@"
                CREATE TABLE game_role_entity (id bigint PRIMARY KEY);
                CREATE TABLE game_role_advertisement_entity (role_id text);
                CREATE TABLE game_advertisement_reward_entity (role_id text);
                CREATE TABLE game_web_shop_order_entity (role_id bigint);
                CREATE TABLE game_player_order_entity (role_register_time bigint);
                CREATE TABLE game_redeem_code_channel_entity (role_usage_limit integer);
                CREATE TABLE game_redeem_code_channel_role_usage_entity (channel_id bigint, role_id bigint);
                CREATE UNIQUE INDEX ux_redeem_channel_role_usage ON game_redeem_code_channel_role_usage_entity(channel_id, role_id);
                INSERT INTO game_role_entity VALUES (42);
                INSERT INTO game_role_advertisement_entity VALUES ('42');
                INSERT INTO game_advertisement_reward_entity VALUES ('42');
                INSERT INTO game_web_shop_order_entity VALUES (42);
                INSERT INTO game_player_order_entity VALUES (123);
                INSERT INTO game_redeem_code_channel_entity VALUES (1);
                INSERT INTO game_redeem_code_channel_role_usage_entity VALUES (3,42);");

            GamePlayerSchemaMigration.Apply(connection);
            GamePlayerSchemaMigration.Apply(connection);
            Assert.Equal(1, connection.Ado.GetInt(@"
                SELECT count(*) FROM game_player_entity p
                JOIN game_player_advertisement_entity a ON a.player_id = p.id::text
                JOIN game_advertisement_reward_entity r ON r.player_id = p.id::text
                JOIN game_web_shop_order_entity s ON s.player_id = p.id
                JOIN game_redeem_code_channel_player_usage_entity u ON u.player_id = p.id
                WHERE p.id = 42 AND u.channel_id = 3"));
            Assert.Equal(1, connection.Ado.GetInt("SELECT player_usage_limit FROM game_redeem_code_channel_entity"));
            Assert.Equal(123, connection.Ado.GetInt("SELECT player_register_time FROM game_player_order_entity"));
            Assert.Equal(0, connection.Ado.ExecuteCommand("INSERT INTO game_redeem_code_channel_player_usage_entity VALUES (3,42) ON CONFLICT (channel_id, player_id) DO NOTHING"));
        }
    }

    // TODO(GamePlayerMigration): 移除菜单旧键映射时，将此用例改为验证新主键与存量授权引用的一致性。
    [Fact]
    public void PublishedMenuAndGrantIdentifiersRemainStable()
    {
        foreach (var action in new[] { "page", "detail", "add", "update", "delete", "sync", "updateToSandBox", "updateToUnSandBox" })
        {
            Assert.Equal(StableSeedId.Menu("gameRoleEntity:" + action), StableSeedId.Menu("gamePlayerEntity:" + action));
            Assert.Equal(StableSeedId.RoleMenu("sys_admin", "gameRoleEntity:" + action), StableSeedId.RoleMenu("sys_admin", "gamePlayerEntity:" + action));
        }

        Assert.Equal(StableSeedId.Menu("route:gameRoleEntity"), StableSeedId.Menu("route:gamePlayerEntity"));
    }
}
