-- 仅交付，禁止自动运行。旧会话不可推断包归属，须人工确认清单并独立处理后，空表才能换索引。
BEGIN;
LOCK TABLE game_purchase_order_we_chat_session_entity IN ACCESS EXCLUSIVE MODE;
WITH ranked AS (
    SELECT application_id, open_id, id, expires_at,
           count(*) OVER w AS total,
           count(*) FILTER (WHERE expires_at <= extract(epoch FROM now())) OVER w AS expired,
           row_number() OVER (PARTITION BY application_id, open_id ORDER BY expires_at DESC, id DESC) AS position
    FROM game_purchase_order_we_chat_session_entity
    WINDOW w AS (PARTITION BY application_id, open_id)
)
SELECT application_id, open_id, id AS latest_id, expires_at, total, expired
FROM ranked WHERE position = 1 ORDER BY total DESC;
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM game_purchase_order_we_chat_session_entity) THEN
        RAISE EXCEPTION '旧会话须人工确认并移出，脚本不会自动删除或回填';
    END IF;
END $$;
DROP INDEX IF EXISTS ux_game_purchase_order_wechat_session;
ALTER TABLE game_purchase_order_we_chat_session_entity
    DROP COLUMN environment,
    ADD COLUMN package_id bigint NOT NULL CHECK (package_id > 0),
    ADD COLUMN app_id varchar(256) NOT NULL CHECK (btrim(app_id) <> '');
CREATE UNIQUE INDEX ux_game_purchase_order_wechat_session
    ON game_purchase_order_we_chat_session_entity(application_id, package_id, app_id, open_id);
COMMIT;
