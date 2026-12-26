-- 仅用于已有 PostgreSQL 主库。先备份并停止旧版订单读写，确认当前 schema 后人工执行。
-- 旧版仍会读写这两列，不能混用新旧版本。新装库由实体建表，无需执行本脚本。
-- 仅移除旧键及其摘要，保留所有订单、订单号、交易流水、权益占位与履约记录。
BEGIN;
SET LOCAL lock_timeout = '10s';
LOCK TABLE game_purchase_order_entity IN ACCESS EXCLUSIVE MODE;
DROP INDEX IF EXISTS ux_game_purchase_order_request;
ALTER TABLE game_purchase_order_entity
    DROP COLUMN IF EXISTS client_request_id,
    DROP COLUMN IF EXISTS intent_digest;
COMMIT;
