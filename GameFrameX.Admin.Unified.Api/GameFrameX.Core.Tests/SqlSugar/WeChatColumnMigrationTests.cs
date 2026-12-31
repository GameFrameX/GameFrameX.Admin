using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

public sealed class WeChatColumnMigrationTests
{
    [SkippableFact]
    public void RepeatedInitializationPreservesExistingWeChatIdentifiers()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var instance, out var reason), reason);
        using (var owned = instance!)
        {
            var configuration = new ConnectionConfig { ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = owned.ConnectionString };
            MainDatabaseInitializer.EnsureReady(configuration);
            using (var database = MainDatabaseInitializer.OpenMaintenanceConnection(configuration))
            {
                database.Insertable(new ApplicationEntity { Id = 101, Name = "Sample", Code = "sample" }).ExecuteCommand();
                database.Insertable(new GameAppPackageEntity
                {
                    Id = 201, ApplicationId = 101, Name = "test", PackageName = "test",
                    PlatformCode = "ios", PlatformName = "iOS", ChannelCode = "official", ChannelName = "Official"
                }).ExecuteCommand();
                database.Insertable(new GameWeChatMiniGameSessionEntity
                {
                    Id = 301, ApplicationId = 101, PackageId = 201,
                    UserId = 501, WeChatApplicationId = "session", OpenId = "player", SessionKeyCipherText = "fixture"
                }).ExecuteCommand();
                database.Insertable(new GameWeChatMiniGameBindingEntity
                {
                    Id = 401, ApplicationId = 101, UserId = 501,
                    WeChatApplicationId = "binding", PayerDigest = "payer", VerificationSource = "fixture"
                }).ExecuteCommand();
                database.Insertable(new SystemWechatPayEntity { Id = 601, ApplicationId = "provider", SubApplicationId = "merchant" }).ExecuteCommand();
                database.Ado.ExecuteCommand(@"
                    ALTER TABLE game_we_chat_mini_game_session_entity RENAME COLUMN we_chat_application_id TO app_id;
                    ALTER TABLE game_we_chat_mini_game_binding_entity RENAME COLUMN we_chat_application_id TO we_chat_app_id;
                    ALTER TABLE system_wechat_pay_entity RENAME COLUMN application_id TO app_id;
                    ALTER TABLE system_wechat_pay_entity RENAME COLUMN sub_application_id TO sub_app_id;");
            }

            MainDatabaseInitializer.EnsureReady(configuration);
            MainDatabaseInitializer.EnsureReady(configuration);
            using (var database = MainDatabaseInitializer.OpenMaintenanceConnection(configuration))
            {
                Assert.Equal("session", database.Queryable<GameWeChatMiniGameSessionEntity>().Single().WeChatApplicationId);
                Assert.Equal("binding", database.Queryable<GameWeChatMiniGameBindingEntity>().Single().WeChatApplicationId);
                var payment = database.Queryable<SystemWechatPayEntity>().Single();
                Assert.Equal("provider", payment.ApplicationId);
                Assert.Equal("merchant", payment.SubApplicationId);
                Assert.Equal(0, database.Ado.GetInt(@"SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = current_schema()
                    AND table_name IN ('game_we_chat_mini_game_session_entity', 'game_we_chat_mini_game_binding_entity', 'system_wechat_pay_entity')
                    AND column_name IN ('app_id', 'we_chat_app_id', 'sub_app_id')"));
            }
        }
    }
}