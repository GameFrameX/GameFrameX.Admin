-- PostgreSQL，停写并完成全库备份后，在目标业务 schema 运行。用 psql -v ON_ERROR_STOP=1。
BEGIN;
SET LOCAL lock_timeout = '10s';
-- 部分历史安装缺少这两个业务映射，已有记录必须原样保留。
CREATE TABLE IF NOT EXISTS game_purchase_operator_request_entity (
 id bigint PRIMARY KEY, created_id bigint,created_name varchar(255),created_time bigint NOT NULL,
 update_count integer,update_time bigint,updated_id bigint,updated_name varchar(255),is_deleted boolean,
 delete_time bigint,deleted_id bigint,deleted_name varchar(255),row_version bigint,is_enabled boolean,
 application_id bigint NOT NULL,purchase_order_id bigint NOT NULL,operator_id bigint NOT NULL,
 action integer NOT NULL,reason varchar(512) NOT NULL);
CREATE TABLE IF NOT EXISTS game_purchase_signature_nonce_entity (
 id bigint PRIMARY KEY, created_id bigint,created_name varchar(255),created_time bigint NOT NULL,
 update_count integer,update_time bigint,updated_id bigint,updated_name varchar(255),is_deleted boolean,
 delete_time bigint,deleted_id bigint,deleted_name varchar(255),row_version bigint,is_enabled boolean,
 digest varchar(256) NOT NULL,expires_at bigint NOT NULL);
CREATE UNIQUE INDEX IF NOT EXISTS ux_purchase_nonce_digest ON game_purchase_signature_nonce_entity(digest);
CREATE INDEX IF NOT EXISTS idx_purchase_nonce_expiry ON game_purchase_signature_nonce_entity(expires_at);
CREATE INDEX IF NOT EXISTS idx_purchase_ops_order ON game_purchase_operator_request_entity(application_id,purchase_order_id);
DO $reference$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid='game_purchase_operator_request_entity'::regclass AND conname='fk_business_application') THEN
 ALTER TABLE game_purchase_operator_request_entity ADD CONSTRAINT fk_business_application FOREIGN KEY (application_id) REFERENCES application_entity(id) ON DELETE RESTRICT;
 END IF;
END $reference$;
LOCK TABLE game_order_entity, game_purchase_order_entity, game_purchase_order_fulfillment_entity,
 game_purchase_order_channel_transaction_entity, game_purchase_operator_request_entity,
 game_purchase_order_page_snapshot_entity, game_order_fulfillment_entity IN ACCESS EXCLUSIVE MODE;

-- 一切转换都以旧主键查表，绝不以两个表主键恰巧相等为依据。
CREATE TEMP TABLE order_mapping ON COMMIT DROP AS
 SELECT id AS previous_id, application_id, game_order_id, public_order_id, fulfillment_key
 FROM game_purchase_order_entity;
ALTER TABLE order_mapping ADD PRIMARY KEY(previous_id), ADD UNIQUE(game_order_id), ADD UNIQUE(application_id,public_order_id);
DO $validation$
DECLARE raw_response text; acknowledgement jsonb;
BEGIN
 IF EXISTS (
 SELECT 1 FROM game_purchase_order_entity p FULL JOIN game_order_entity g ON g.id=p.game_order_id
 -- Report 可自行指定外部单号。仅专属渠道、直连证据或无上报归属的完整生成号提示缺失关联。
 WHERE (p.id IS NULL AND (g.pay_channel='wechatminigame'
 OR (g.report_key IS NULL AND g.order_id ~ '^PO[0-9]{6}[0123456789ABCDEFGHJKMNPQRSTVWXYZ]{22}$'))) OR (p.id IS NOT NULL AND
 (g.id IS NULL OR p.public_order_id NOT LIKE 'PO%' OR p.channel_out_trade_no IS DISTINCT FROM p.public_order_id
 OR (g.application_id,g.order_id,g.account_id,g.player_id,g.area_id,g.source_package_id,g.effective_package_id,
     g.payment_config_version_id,g.amount,g.product_id,g.pay_channel,g.content,g.expires_at,g.is_sandbox,g.is_deleted)
 IS DISTINCT FROM
 (p.application_id,p.public_order_id,p.account_id,p.player_id,p.area_id,p.source_package_id,p.effective_package_id,
     p.payment_config_version_id,p.amount_minor,p.product_id,p.channel,p.grant_spec_json,p.expires_at,p.environment='sandbox',p.is_deleted)
 OR p.id<=0 OR g.id<=0 OR p.public_order_id IS NULL OR p.payment_state IS NULL OR p.delivery_state IS NULL OR p.refund_state IS NULL
 OR (p.payment_state IN ('paid','latePaid') AND (p.fulfillment_key IS DISTINCT FROM 'purchase:'||p.application_id||':'||p.public_order_id
 OR NOT EXISTS (SELECT 1 FROM game_purchase_order_channel_transaction_entity t WHERE t.application_id=p.application_id
 AND t.purchase_order_id=p.id AND t.result='confirmed' AND t.environment=p.environment AND t.channel=p.channel
 AND t.merchant_scope=p.merchant_scope AND t.provider_transaction_id=p.provider_transaction_id
 AND t.out_trade_no=p.public_order_id AND t.amount_minor=p.amount_minor AND t.currency=p.currency)))
 OR (p.payment_state IN ('pendingPayment','closedUnpaid') AND (p.delivery_state<>'none' OR p.refund_state<>'none'
 OR p.provider_transaction_id IS NOT NULL OR p.fulfillment_key IS NOT NULL))
 OR p.environment NOT IN ('sandbox','release') OR p.payment_state NOT IN ('pendingPayment','closedUnpaid','paid','latePaid')
 OR p.delivery_state NOT IN ('none','pending','inFlight','awaitingReceipt','granted','settled','review')
 OR p.refund_state NOT IN ('none','requested','confirmed','reviewed')
 OR (g.provider_transaction_id IS NOT NULL AND g.provider_transaction_id IS DISTINCT FROM p.provider_transaction_id)
 OR (g.receipt_json IS NOT NULL AND g.receipt_json IS DISTINCT FROM p.receipt_json)
 OR (g.currency IS NOT NULL AND g.currency IS DISTINCT FROM p.currency)
 OR g.status IS DISTINCT FROM CASE WHEN p.delivery_state='settled' THEN 3 ELSE 1 END
 OR (p.payment_state IN ('paid','latePaid')) IS DISTINCT FROM (p.provider_transaction_id IS NOT NULL AND p.fulfillment_key IS NOT NULL)
 OR (p.delivery_state='settled' AND (p.receipt_id IS NULL OR NOT EXISTS (
 SELECT 1 FROM game_order_fulfillment_entity l WHERE l.application_id=p.application_id AND l.order_id=g.id
 AND l.idempotency_key=p.fulfillment_key AND l.status=2 AND l.dispatch_protocol='purchase-order-v1'))))))
 THEN RAISE EXCEPTION '订单孤儿、状态或冻结数据不一致'; END IF;
 -- 逆向核验每笔已确认交易，防止重复通知被判为 duplicate 后原单仍未入账。
 IF EXISTS (
 SELECT 1 FROM game_purchase_order_channel_transaction_entity t
 LEFT JOIN game_purchase_order_entity p ON p.id=t.purchase_order_id AND p.application_id=t.application_id
 WHERE t.result='confirmed' AND (p.id IS NULL OR p.payment_state NOT IN ('paid','latePaid')
 OR (t.environment,t.channel,t.merchant_scope,t.provider_transaction_id,t.out_trade_no,t.amount_minor,t.currency)
 IS DISTINCT FROM (p.environment,p.channel,p.merchant_scope,p.provider_transaction_id,p.public_order_id,p.amount_minor,p.currency)))
 THEN RAISE EXCEPTION '已确认流水与支付事实不一致'; END IF;

 -- 结算事务将同一份游戏服回执写入订单、意图和公共账本。未知回执允许待核对，禁止推断成功。
 IF EXISTS (
 SELECT 1 FROM game_purchase_order_entity p
 LEFT JOIN game_purchase_order_fulfillment_entity f ON f.purchase_order_id=p.id AND f.application_id=p.application_id
 LEFT JOIN game_order_fulfillment_entity l ON l.order_id=p.game_order_id AND l.application_id=p.application_id
     AND (l.type=1 OR l.dispatch_protocol='purchase-order-v1' OR l.idempotency_key=p.fulfillment_key)
 WHERE (p.payment_state IN ('paid','latePaid') AND p.delivery_state='none')
 OR (f.purchase_order_id IS NOT NULL AND (p.payment_state NOT IN ('paid','latePaid')
     OR f.environment IS DISTINCT FROM p.environment OR f.area_id IS DISTINCT FROM p.area_id
     OR f.state IS NULL OR f.state NOT IN ('pending','inFlight','awaitingReceipt','review','settled')))
 OR (l.order_id IS NOT NULL AND (l.type IS DISTINCT FROM 1 OR l.dispatch_protocol IS DISTINCT FROM 'purchase-order-v1'
     OR l.idempotency_key IS DISTINCT FROM p.fulfillment_key OR l.status IS NULL OR l.status NOT IN (2,3)
     OR f.purchase_order_id IS NULL OR (l.status=2) IS DISTINCT FROM (p.delivery_state='settled')))
 OR (f.state='review' AND p.delivery_state<>'review')
 OR (p.delivery_state='review' AND f.purchase_order_id IS NULL)
 OR (p.delivery_state<>'settled' AND (p.receipt_id IS NOT NULL OR p.receipt_json IS NOT NULL
     OR p.entitlement_revision IS NOT NULL OR f.state='settled' OR f.receipt_id IS NOT NULL OR f.entitlement_revision IS NOT NULL))
 OR (p.delivery_state='settled' AND (f.state IS DISTINCT FROM 'settled'
     OR nullif(p.receipt_id,'') IS NULL OR p.entitlement_revision IS NULL
     OR p.receipt_json IS NULL OR f.receipt_id IS DISTINCT FROM p.receipt_id
     OR f.entitlement_revision IS DISTINCT FROM p.entitlement_revision OR f.last_ack_json IS DISTINCT FROM p.receipt_json
     OR l.receiver_receipt IS DISTINCT FROM p.receipt_json
     -- PostgreSQL 16。先检查原文，jsonb 会折叠同名键并规范化数字，不能用它判断线协议。
     OR p.receipt_json IS NOT JSON OBJECT WITH UNIQUE KEYS
     -- NumberStyles.None 允许前导零，正 Int64 按去零后的长度和字典序判断，保留原文关联。
     OR p.entitlement_revision !~ '^0*[1-9][0-9]*$'
     OR (length(ltrim(p.entitlement_revision,'0')),ltrim(p.entitlement_revision,'0') COLLATE "C")
         > (19,'9223372036854775807')
     -- ReadAcknowledgement 严格区分大小写、类型和未知键。Classify 结算需要全部十个字段。
     OR NOT (SELECT count(*) FILTER (WHERE key<>'message')=10 AND bool_and(
         CASE key
           WHEN 'schemaVersion' THEN value::text='1'
           WHEN 'code' THEN value::text IN ('0','-0','1')
           WHEN 'granted' THEN value::text='true'
           WHEN 'final' THEN value::text='true'
           WHEN 'committedAt' THEN value::text ~ '^[1-9][0-9]*$'
             AND (length(value::text),value::text COLLATE "C") <= (19,'9223372036854775807')
           WHEN 'fulfillmentKey' THEN json_typeof(value)='string' AND value#>>'{}'=p.fulfillment_key
           WHEN 'orderId' THEN json_typeof(value)='string' AND value#>>'{}'=p.public_order_id
           WHEN 'grantDigest' THEN json_typeof(value)='string' AND value#>>'{}'=p.grant_digest
           WHEN 'receiptId' THEN json_typeof(value)='string' AND value#>>'{}'=p.receipt_id
           WHEN 'entitlementRevision' THEN json_typeof(value)='string' AND value#>>'{}'=p.entitlement_revision
           WHEN 'message' THEN json_typeof(value) IN ('string','null')
           ELSE false
         END IS TRUE)
       FROM json_each(p.receipt_json::json)))))
 THEN RAISE EXCEPTION '订单、履约意图、回执或公共账本状态不一致'; END IF;
 -- 非终态可保留超时、网关错误或未授予响应，但明确已授予的回执必须人工核对。
 FOR raw_response IN
   SELECT f.last_ack_json FROM game_purchase_order_fulfillment_entity f JOIN game_purchase_order_entity p
     ON p.id=f.purchase_order_id WHERE p.delivery_state<>'settled' AND f.last_ack_json IS NOT NULL
   UNION ALL
   SELECT l.receiver_receipt FROM game_order_fulfillment_entity l JOIN game_purchase_order_entity p
     ON p.game_order_id=l.order_id WHERE l.dispatch_protocol='purchase-order-v1' AND l.status=3 AND l.receiver_receipt IS NOT NULL
 LOOP
   BEGIN
     acknowledgement := raw_response::jsonb;
   EXCEPTION WHEN invalid_text_representation THEN
     CONTINUE;
   END;
   IF acknowledgement @> '{"final":true,"granted":true}'::jsonb THEN
     RAISE EXCEPTION '未结算履约存在成功回执';
   END IF;
 END LOOP;
 IF EXISTS (SELECT 1 FROM game_order_fulfillment_entity l LEFT JOIN game_order_entity g
 ON l.order_id=g.id AND l.application_id=g.application_id WHERE g.id IS NULL)
 OR EXISTS (SELECT 1 FROM game_order_fulfillment_entity l LEFT JOIN order_mapping m
 ON m.application_id=l.application_id AND m.game_order_id=l.order_id AND m.fulfillment_key=l.idempotency_key
 WHERE l.dispatch_protocol='purchase-order-v1' AND m.previous_id IS NULL)
 OR EXISTS (SELECT 1 FROM game_purchase_order_fulfillment_entity f LEFT JOIN order_mapping m
 ON m.previous_id=f.purchase_order_id AND m.application_id=f.application_id
 AND m.public_order_id=f.public_order_id AND m.fulfillment_key=f.fulfillment_key WHERE m.previous_id IS NULL)
 OR EXISTS (SELECT 1 FROM game_purchase_operator_request_entity r LEFT JOIN order_mapping m
 ON m.previous_id=r.purchase_order_id AND m.application_id=r.application_id WHERE m.previous_id IS NULL)
 OR EXISTS (SELECT 1 FROM game_purchase_order_channel_transaction_entity t LEFT JOIN order_mapping m
 ON m.previous_id=t.purchase_order_id AND m.application_id=t.application_id WHERE t.purchase_order_id<>0 AND m.previous_id IS NULL)
 THEN RAISE EXCEPTION '履约、流水或操作记录无法映射'; END IF;
 IF EXISTS (SELECT 1 FROM game_purchase_order_page_snapshot_entity s
 CROSS JOIN LATERAL jsonb_array_elements_text(s.member_order_ids::jsonb) item
 LEFT JOIN game_purchase_order_entity p ON p.id=item::bigint AND p.application_id=s.application_id
 AND p.account_id=s.account_id AND p.player_id=s.player_id AND p.area_id=s.area_id AND p.source_package_id=s.source_package_id
 WHERE p.id IS NULL) THEN RAISE EXCEPTION '分页快照成员无法映射'; END IF;
END $validation$;

-- 从原列复制精确物理类型。新增可空列仅供直连使用。
DO $columns$
DECLARE
 field_name text;
 field_type text;
 assignments text := '';
BEGIN
 FOREACH field_name IN ARRAY ARRAY['qualification_key','channel_config_revision','environment','protocol_version',
 'catalog_version','offer_key','product_type','season_id','season_start_at','season_end_at','payment_observed_at',
 'selection_json','exclusivity_group','grant_digest','merchant_scope','channel_payer_digest','last_channel_query_at',
 'channel_query_observation','observed_channel_transaction_id','observed_channel_paid_at','payment_review_owner',
 'payment_review_due_at','payment_state','delivery_state','refund_state','paid_at','fulfillment_key','receipt_id','entitlement_revision']
 LOOP
 SELECT format_type(atttypid,atttypmod) INTO STRICT field_type FROM pg_attribute
 WHERE attrelid='game_purchase_order_entity'::regclass AND attname=field_name AND NOT attisdropped;
 EXECUTE format('ALTER TABLE game_order_entity ADD COLUMN %I %s',field_name,field_type);
 assignments := assignments || format('%I=p.%I, ',field_name,field_name);
 END LOOP;
 DROP INDEX ux_game_order_provider_transaction;
 -- 通用表旧版交易号上限 255，直连上限 256。禁止隐式截短。
 IF EXISTS (SELECT 1 FROM game_order_entity WHERE length(provider_transaction_id)>256) THEN
 RAISE EXCEPTION '通用订单交易号超过 256 字符'; END IF;
 ALTER TABLE game_order_entity ALTER COLUMN provider_transaction_id TYPE varchar(256);
 EXECUTE 'UPDATE game_order_entity g SET ' || assignments ||
 'currency=p.currency,provider_transaction_id=p.provider_transaction_id,receipt_json=p.receipt_json,
 update_time=greatest(g.update_time,p.update_time),
 status=CASE WHEN p.refund_state=''confirmed'' THEN 7 WHEN p.refund_state=''requested'' THEN 4 WHEN p.delivery_state=''settled'' THEN 3 WHEN p.payment_state=''closedUnpaid'' THEN 9
 WHEN p.payment_state IN (''paid'',''latePaid'') THEN 2 ELSE 1 END
 FROM game_purchase_order_entity p WHERE g.id=p.game_order_id';
END $columns$;
UPDATE game_order_entity SET environment='',merchant_scope='',protocol_version=0 WHERE payment_state IS NULL;
ALTER TABLE game_order_entity ALTER COLUMN environment SET NOT NULL, ALTER COLUMN environment SET DEFAULT '',
 ALTER COLUMN merchant_scope SET NOT NULL, ALTER COLUMN merchant_scope SET DEFAULT '',
 ALTER COLUMN protocol_version SET NOT NULL, ALTER COLUMN protocol_version SET DEFAULT 0;

UPDATE game_purchase_order_fulfillment_entity f SET purchase_order_id=m.game_order_id FROM order_mapping m WHERE f.purchase_order_id=m.previous_id;
UPDATE game_purchase_order_channel_transaction_entity t SET purchase_order_id=m.game_order_id FROM order_mapping m WHERE t.purchase_order_id=m.previous_id AND t.purchase_order_id<>0;
UPDATE game_purchase_operator_request_entity r SET purchase_order_id=m.game_order_id FROM order_mapping m WHERE r.purchase_order_id=m.previous_id;
UPDATE game_purchase_order_page_snapshot_entity s SET member_order_ids=(
 SELECT coalesce(jsonb_agg(m.game_order_id ORDER BY item.position),'[]'::jsonb)::text
 FROM jsonb_array_elements_text(s.member_order_ids::jsonb) WITH ORDINALITY item(value,position)
 JOIN order_mapping m ON m.previous_id=item.value::bigint);
-- 将旧表连同旧索引移出业务 schema，保留原始证据。若已迁移或存在同名归档，整个事务失败。
ALTER TABLE game_order_entity ADD CONSTRAINT ck_mini_revision CHECK ((((pay_channel)::text <> 'wechatminigame'::text) OR ((payment_config_version_id IS NOT NULL) AND (channel_config_revision IS NOT NULL) AND (channel_config_revision = payment_config_version_id) AND (channel_config_revision > 0) AND (length((merchant_scope)::text) > 0))));
ALTER TABLE game_order_entity ADD CONSTRAINT ck_order_projection CHECK (payment_state IS NULL OR status = CASE WHEN refund_state='confirmed' THEN 7 WHEN refund_state='requested' THEN 4 WHEN delivery_state='settled' THEN 3 WHEN payment_state='closedUnpaid' THEN 9 WHEN payment_state='paid' THEN 2 WHEN payment_state='latePaid' THEN 2 WHEN payment_state='pendingPayment' THEN 1 ELSE -1 END);
CREATE SCHEMA order_migration_archive;
ALTER TABLE game_purchase_order_entity SET SCHEMA order_migration_archive;
CREATE UNIQUE INDEX ux_game_order_provider_transaction ON game_order_entity(application_id,pay_channel,environment,merchant_scope,provider_transaction_id);
CREATE UNIQUE INDEX ux_game_purchase_order_public_id ON game_order_entity(application_id,order_id);
CREATE UNIQUE INDEX ux_game_purchase_order_qualification ON game_order_entity(qualification_key);
CREATE UNIQUE INDEX ux_game_order_fulfillment_key ON game_order_entity(application_id,fulfillment_key);
CREATE INDEX idx_game_purchase_order_pending ON game_order_entity(application_id,environment,account_id,player_id,area_id,created_time);
COMMIT;
