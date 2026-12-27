-- PostgreSQL，停写并完成全库备份后，在目标业务 schema 运行。用 psql -X -v ON_ERROR_STOP=1 -f scripts/drop-order-state-columns.sql。
-- 订单行只保留 status 一套状态：移除直连订单的支付、履约、退款三个字符串状态列及其投影约束。
-- 适用：已按统一订单结构建表的库（列由 CodeFirst 补齐，或执行过旧版 unify-game-orders.sql）。可重复执行。
BEGIN;
SET LOCAL lock_timeout = '10s';
LOCK TABLE game_order_entity IN ACCESS EXCLUSIVE MODE;

-- 协议版本是直连订单的判别依据。统一后由应用建单的直连行协议版本为 0，按原状态列补齐。
DO $protocol$
BEGIN
 IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema=current_schema()
  AND table_name='game_order_entity' AND column_name='payment_state') THEN
  UPDATE game_order_entity SET protocol_version=1 WHERE protocol_version<1 AND payment_state IS NOT NULL;
 END IF;
END $protocol$;

ALTER TABLE game_order_entity DROP CONSTRAINT IF EXISTS ck_order_projection;
ALTER TABLE game_order_entity
 DROP COLUMN IF EXISTS payment_state,
 DROP COLUMN IF EXISTS delivery_state,
 DROP COLUMN IF EXISTS refund_state;
COMMIT;
