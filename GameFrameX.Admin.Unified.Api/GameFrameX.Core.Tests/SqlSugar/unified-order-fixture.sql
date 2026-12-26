-- 只允许在空的、隔离的 PostgreSQL 测试库装载。模拟旧表子集，含主键交叉、迟付、已退款和未绑定通知。
BEGIN;
DO $$ BEGIN
 IF current_database() NOT LIKE 'order_test_%' OR to_regclass('game_order_entity') IS NOT NULL THEN
 RAISE EXCEPTION 'requires empty order_test_ database'; END IF;
END $$;
CREATE TABLE application_entity(id bigint PRIMARY KEY);
INSERT INTO application_entity VALUES(1);
CREATE TABLE game_order_entity(id bigint primary key,application_id bigint,order_id text,account_id text,player_id text,area_id bigint,source_package_id bigint,effective_package_id bigint,payment_config_version_id bigint,amount bigint,product_id text,pay_channel varchar(256),content text,expires_at bigint,is_sandbox boolean,is_deleted boolean,provider_transaction_id text,receipt_json text,currency text,status integer,update_time bigint,created_time bigint);
CREATE UNIQUE INDEX ux_game_order_provider_transaction ON game_order_entity(application_id,pay_channel,provider_transaction_id);
INSERT INTO game_order_entity SELECT i,1,'PO'||i,'a','p',2,3,3,4,600,'goods','wechatminigame','{}',500,true,false,null,null,null,case when i=13 then 3 else 1 end,100,99 FROM generate_series(11,14) i;
INSERT INTO game_order_entity(id,application_id,order_id,pay_channel,status) VALUES(101,1,'101','wechat',2);
CREATE TABLE game_purchase_order_entity AS SELECT id+90 id,id game_order_id, application_id,order_id public_order_id,order_id channel_out_trade_no,account_id,player_id,area_id,source_package_id,effective_package_id,payment_config_version_id,amount amount_minor,product_id,pay_channel channel,content grant_spec_json,expires_at,is_deleted,case when id in (12,13) then 'txn'||id end provider_transaction_id,receipt_json,'CNY'::text currency,update_time,
null::text qualification_key,4::bigint channel_config_revision,'sandbox'::text environment,1 protocol_version,'catalog'::text catalog_version,'offer'::text offer_key,'type'::text product_type,null::text season_id,0::bigint season_start_at,0::bigint season_end_at,0::bigint payment_observed_at,null::text selection_json,null::text exclusivity_group,'digest'::text grant_digest,'merchant'::text merchant_scope,null::text channel_payer_digest,0::bigint last_channel_query_at,null::text channel_query_observation,null::text observed_channel_transaction_id,0::bigint observed_channel_paid_at,null::text payment_review_owner,0::bigint payment_review_due_at,
case id when 11 then 'pendingPayment' when 12 then 'latePaid' when 13 then 'paid' else 'closedUnpaid' end payment_state,case id when 12 then 'pending' when 13 then 'settled' else 'none' end delivery_state,'none'::text refund_state,0::bigint paid_at,case when id in(12,13) then 'purchase:1:PO'||id end fulfillment_key,case when id=13 then 'receipt' end receipt_id,null::text entitlement_revision FROM game_order_entity WHERE id<100;
CREATE TABLE game_purchase_order_fulfillment_entity AS SELECT application_id,id purchase_order_id,public_order_id,fulfillment_key FROM game_purchase_order_entity WHERE id IN(102,103);
CREATE TABLE game_purchase_order_channel_transaction_entity AS SELECT application_id,id purchase_order_id,environment,channel,merchant_scope,provider_transaction_id,public_order_id out_trade_no,amount_minor,currency,'confirmed'::text result FROM game_purchase_order_entity WHERE id in (102,103);
INSERT INTO game_purchase_order_channel_transaction_entity(application_id,purchase_order_id,result) VALUES(1,0,'unbound');
CREATE TABLE game_purchase_operator_request_entity AS SELECT 1 application_id,103::bigint purchase_order_id;
CREATE TABLE game_purchase_order_page_snapshot_entity AS SELECT 1 application_id,'a'::text account_id,'p'::text player_id,2 area_id,3 source_package_id,'[102,101]'::text member_order_ids;
CREATE TABLE game_order_fulfillment_entity AS SELECT 1 application_id,13::bigint order_id,'purchase:1:PO13'::text idempotency_key,2 status,'purchase-order-v1'::text dispatch_protocol;
ALTER TABLE game_purchase_order_entity ALTER COLUMN payment_state TYPE varchar(256), ALTER COLUMN delivery_state TYPE varchar(256), ALTER COLUMN refund_state TYPE varchar(256);
ALTER TABLE game_order_entity ADD COLUMN report_key text;
UPDATE game_order_entity SET order_id='PO-ordinary-8004', report_key='PO-ordinary-8004', pay_channel='7' WHERE id=101;
UPDATE game_purchase_order_entity SET refund_state='confirmed', entitlement_revision='1',
 receipt_json=jsonb_build_object('schemaVersion',1,'code',0,'final',true,'granted',true,'committedAt',101,
 'orderId',public_order_id,'fulfillmentKey',fulfillment_key,'grantDigest',grant_digest,
 'receiptId',receipt_id,'entitlementRevision','1')::text WHERE id=103;
ALTER TABLE game_purchase_order_fulfillment_entity ADD COLUMN environment text, ADD COLUMN area_id bigint,
 ADD COLUMN state text, ADD COLUMN receipt_id text, ADD COLUMN entitlement_revision text, ADD COLUMN last_ack_json text;
UPDATE game_purchase_order_fulfillment_entity f SET environment=p.environment,area_id=p.area_id,state=p.delivery_state,
 receipt_id=p.receipt_id,entitlement_revision=p.entitlement_revision,last_ack_json=p.receipt_json
 FROM game_purchase_order_entity p WHERE p.id=f.purchase_order_id;
ALTER TABLE game_order_fulfillment_entity ADD COLUMN type integer DEFAULT 1, ADD COLUMN receiver_receipt text;
UPDATE game_order_fulfillment_entity SET receiver_receipt=(SELECT receipt_json FROM game_purchase_order_entity WHERE id=103);
COMMIT;
