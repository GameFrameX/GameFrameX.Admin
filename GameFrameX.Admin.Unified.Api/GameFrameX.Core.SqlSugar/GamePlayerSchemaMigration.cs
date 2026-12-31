using SqlSugar;

namespace GameFrameX.Core.SqlSugar;

// TODO(GamePlayerMigration): 所有主库完成表、列和索引升级，且不再支持从旧结构直接升级或恢复后，移除此类及启动调用。
/// <summary>在主库初始化事务中原地升级角色表。旧名仅作为持久化标识使用，冲突时交由事务回滚。</summary>
public static class GamePlayerSchemaMigration
{
    public static void Apply(ISqlSugarClient database)
    {
        if (database.CurrentConnectionConfig.DbType != DbType.PostgreSQL)
        {
            return;
        }

        database.Ado.ExecuteCommand(@"
            DO $migration$
            DECLARE
                mapping record;
            BEGIN
                FOR mapping IN SELECT * FROM (VALUES
                    ('game_role_entity', 'game_player_entity'),
                    ('game_role_advertisement_entity', 'game_player_advertisement_entity'),
                    ('game_redeem_code_channel_role_usage_entity', 'game_redeem_code_channel_player_usage_entity')
                ) AS tables(previous_name, current_name) LOOP
                    IF to_regclass(format('%I.%I', current_schema(), mapping.previous_name)) IS NOT NULL THEN
                        EXECUTE format('ALTER TABLE %I.%I RENAME TO %I', current_schema(), mapping.previous_name, mapping.current_name);
                        EXECUTE format('ALTER INDEX IF EXISTS %I.%I RENAME TO %I', current_schema(),
                            mapping.previous_name || '_pkey', mapping.current_name || '_pkey');
                    END IF;
                END LOOP;

                FOR mapping IN SELECT * FROM (VALUES
                    ('game_player_advertisement_entity', 'role_id', 'player_id'),
                    ('game_advertisement_reward_entity', 'role_id', 'player_id'),
                    ('game_redeem_code_channel_player_usage_entity', 'role_id', 'player_id'),
                    ('game_web_shop_order_entity', 'role_id', 'player_id'),
                    ('game_player_order_entity', 'role_register_time', 'player_register_time'),
                    ('game_redeem_code_channel_entity', 'role_usage_limit', 'player_usage_limit')
                ) AS columns(relation_name, previous_name, current_name) LOOP
                    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = current_schema()
                        AND table_name = mapping.relation_name AND column_name = mapping.previous_name) THEN
                        EXECUTE format('ALTER TABLE %I.%I RENAME COLUMN %I TO %I', current_schema(),
                            mapping.relation_name, mapping.previous_name, mapping.current_name);
                    END IF;
                END LOOP;

                EXECUTE format('ALTER INDEX IF EXISTS %I.ux_redeem_channel_role_usage RENAME TO ux_redeem_channel_player_usage', current_schema());
            END
            $migration$;
            ");
    }
}
