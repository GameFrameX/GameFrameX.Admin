-- 仅在隔离 Edge 测试库中，使用 setup-superadmin 创建的 OrderReview 应用。
DO $$ BEGIN
 IF current_database() <> 'order_test_browser' THEN RAISE EXCEPTION 'requires order_test_browser'; END IF;
END $$;
BEGIN;
SELECT id AS application FROM application_entity WHERE name='OrderReview' \gset
INSERT INTO game_app_package_entity(id,application_id,package_name,platform_code,platform_name,channel_code,channel_name,name,created_time,is_deleted,is_enabled) VALUES(8001,:application,'order.fixture','ios','iOS','official','Official','OrderPackage',extract(epoch from now()),false,true);
INSERT INTO game_area_entity(id,application_id,http_manage_url,tcp_socket_url,web_socket_url,server_version,server_type,localization_key,allowed_player_profile,server_events,access_controls,server_container_id,server_params,app_version,name,created_time,is_enabled,is_deleted) VALUES(8002,:application,'','','','1','test','fixture','{}','[]','[]','','{}','[]','OrderArea',extract(epoch from now()),true,false);
INSERT INTO game_order_entity(id,application_id,order_id,account_id,player_id,area_id,source_package_id,effective_package_id,amount,product_id,pay_channel,content,is_sandbox,is_deleted,provider_transaction_id,currency,status,created_time,channel,platform,adventure_suffix,environment,merchant_scope,payment_state,delivery_state,refund_state,fulfillment_key)
VALUES(8003,:application,'PO261225ORDERREVIEW00000000001','1001','3001',8002,8001,8001,12800,'100121','fixture','{}',true,false,'paid-fixture','CNY',2,extract(epoch from now()),'','','','sandbox','fixture','paid','pending','none','purchase:'||:application||':PO261225ORDERREVIEW00000000001'),
(8004,:application,'PO-ordinary-8004','1001','3001',8002,8001,8001,650,'100125','wechat','{}',true,false,'ordinary-fixture','CNY',2,extract(epoch from now()),'','','','','',null,null,null,null);
UPDATE game_order_entity SET report_key=order_id, pay_channel='7' WHERE id=8004 AND application_id=:application;
COMMIT;
