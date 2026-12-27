-- PostgreSQL，停写并完成全库备份后，在目标业务 schema 运行。用 psql -X -v ON_ERROR_STOP=1 -f scripts/drop-order-state-columns.sql。
-- 订单行只保留 status 一套状态：移除直连订单的支付、履约、退款三个字符串状态列及其投影约束，
-- 并以 is_direct_purchase 标记列取代协议版本列作为直连订单的判别依据。
-- 适用：已按统一订单结构建表的库（列由 CodeFirst 补齐，或执行过旧版 unify-game-orders.sql）。可重复执行。
BEGIN;
SET LOCAL lock_timeout = '10s';
LOCK TABLE game_order_entity IN ACCESS EXCLUSIVE MODE;

-- 直连标记取代协议版本列与原支付状态列：协议版本大于 0 或支付状态非空的订单行即直连订单。
ALTER TABLE game_order_entity ADD COLUMN IF NOT EXISTS is_direct_purchase boolean NOT NULL DEFAULT false;
DO $direct$
BEGIN
 IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema=current_schema()
  AND table_name='game_order_entity' AND column_name='protocol_version') THEN
  UPDATE game_order_entity SET is_direct_purchase=true WHERE protocol_version>0;
 END IF;
 IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema=current_schema()
  AND table_name='game_order_entity' AND column_name='payment_state') THEN
  UPDATE game_order_entity SET is_direct_purchase=true WHERE payment_state IS NOT NULL;
 END IF;
END $direct$;

ALTER TABLE game_order_entity DROP CONSTRAINT IF EXISTS ck_order_projection;
ALTER TABLE game_order_entity
 DROP COLUMN IF EXISTS payment_state,
 DROP COLUMN IF EXISTS delivery_state,
 DROP COLUMN IF EXISTS refund_state,
 DROP COLUMN IF EXISTS protocol_version;
COMMIT;
