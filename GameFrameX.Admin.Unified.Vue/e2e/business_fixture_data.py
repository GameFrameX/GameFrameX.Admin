import json

def legacy_order_export(web_root, application_id):
    """Install a migrated local export in the disposable host before the browser logs in."""
    folder = web_root / 'Upload' / 'LegacyExport'
    folder.mkdir(parents=True, exist_ok=True)
    name = '941500601.csv'
    (folder / name).write_bytes(b'order\r\nHistorical Business order B\r\n')
    return dict(id=941500601, application_id=application_id, file_scope='Application',
                source_module='gamePlayerOrder', provider='local', file_path='Upload/LegacyExport',
                file_name='historical-orders', suffix='.csv', url='/Upload/LegacyExport/' + name,
                storage_config_id=None, is_deleted=False)


import hashlib


def snapshot_content(item_id=1, count=1):
    """Reward snapshot written into game_player_order_entity.content (same shape the WebShop Buy writes)."""
    return json.dumps({'RewardsItem': [{'Id': item_id, 'Count': count}]})


def seed_reconciliation(insert_row, app):
    """Create an undecided purchase and its read-only receipt in an isolated fixture."""
    order = 941500405
    content = snapshot_content()
    insert_row('game_player_order_entity', dict(id=order, application_id=app, area_id=941500002, player_id='941500102',
        source_package_id=941500802, effective_package_id=941500802, currency='CNY',
        account_id='941500202', order_id='Business reconciliation', amount=101, status=2,
        content=content, product_id='941500502', pay_channel='acceptance',
        provider_transaction_id='reconciliation', is_sandbox=True, is_deleted=False, created_time=1700000000))
    # 账本行键沿用公开单号；待核对行的重试时刻为 0，人工核对可以立即按键查回执。
    key = f'purchase:{app}:Business reconciliation'
    insert_row('game_player_order_fulfillment_entity', dict(id=941500905, order_id=order, application_id=app, player_id='941500102',
        area_id=941500002, account_id='941500202', amount=101, type=1, status=5, idempotency_key=key,
        next_retry_at=0, attempt_count=1, first_attempt_at=1700000000, pay_channel='acceptance', items_json='[]', is_deleted=False))
    return dict(orderId='Business reconciliation', idempotencyKey=key, granted=True, final=True,
                grantDigest=hashlib.sha256(b'[]').hexdigest(), receiptId='receipt-941500905', committedAt=1700000100)


def write_reconciliation_receipt(handler, work, body):
    # 只服务采购对账场景（该场景写出 purchase-receipt.json）；其他场景的按键查询由夹具按「查无记录」应答。
    saved = work/'purchase-receipt.json'
    if handler.path == '/B/game/api/query_player_send_item' and saved.exists():
        receipt = json.loads(saved.read_text())
        valid = body.get('orderId') == receipt['orderId'] and body.get('idempotencyKey') == receipt['idempotencyKey']
        handler.send_response(200)
        handler.send_header('Content-Type', 'application/json')
        handler.end_headers()
        handler.wfile.write(json.dumps({'code': 0 if valid else 1, 'data': json.dumps(receipt) if valid else None}).encode())
        return True
    return False


WEB_SHOP_PACKAGE = 941500901
WEB_SHOP_SIGN = 'isolated-webshop-sign'


def seed_confirmed_payment(insert_row, application, order, public_id, transaction):
    insert_row('game_player_order_channel_transaction_entity', dict(
        id=order, application_id=application, order_id=order, channel='网页支付', environment='', merchant_scope='',
        provider_transaction_id=transaction, out_trade_no=public_id, amount_minor=100, currency='CNY',
        paid_at=1700000000, result='confirmed', is_deleted=False))


def seed_webshop(insert_row, app, review=False, variant=1, scenario=None):
    """Create a web-shop order in an isolated fixture: an unpaid order awaiting the gateway callback, or a paid order whose
    purchase row went to manual review after four pre-send failures (status 8, reason not-sent-exhausted: resendable).
    variant numbers the review order so several cases in one stack each get their own row (unique application + public id)."""
    if not review and not scenario:
        # 分包与分包支付配置：回调按分包验签（易支付 MD5，key 复用 web_shop_params.Sign）。
        insert_row('game_app_package_entity', dict(id=WEB_SHOP_PACKAGE, application_id=app, name='Business webshop package', package_name='business.webshop',
            platform_code='web', platform_name='Web', channel_code='official', channel_name='Official', is_enabled=True, is_deleted=False))
        insert_row('system_config_entity', dict(id=941500902, name='web_shop_params', code=f'web_shop_params:{WEB_SHOP_PACKAGE}',
            value=json.dumps({'Pid': '1001', 'Sign': WEB_SHOP_SIGN, 'Type': 'alipay', 'NotifyUrl': 'https://client.example.test', 'ReturnUrl': 'https://client.example.test/return'}),
            sys_flag=1, group_code='webshop', order_no=100, remark='isolated', is_deleted=False, is_enabled=True))
    content = snapshot_content()
    suffix = '' if variant == 1 else f' {variant}'
    order, public_id, status, transaction = ((941500407, 'Business webshop review', 2, 'webshop-review-txn') if review
                                             else (941500406, 'Business webshop', 1, None))
    if review and variant != 1:
        order, public_id, transaction = 941500410 + variant - 2, f'Business webshop review{suffix}', f'webshop-review-txn-{variant}'
    if scenario:
        order = {'channel': 941500421, 'fractional': 941500422, 'invalid-rewards': 941500423}[scenario]
        public_id = 'Business ' + scenario
    if scenario == 'invalid-rewards':
        content = snapshot_content(count=0)
    insert_row('game_player_order_entity', dict(id=order, application_id=app, area_id=941500002, player_id='941500102', account_id='941500202',
        order_id=public_id, amount=100, status=status, content=content, product_id='941500501',
        is_direct_purchase=scenario == 'channel', pay_channel='apple' if scenario == 'channel' else '网页支付', channel='聚支付平台', platform='web', source_package_id=WEB_SHOP_PACKAGE, effective_package_id=WEB_SHOP_PACKAGE,
        provider_transaction_id=transaction, currency='CNY', is_sandbox=not (review and variant == 2), is_deleted=False, created_time=1700000000))
    if review:
        seed_confirmed_payment(insert_row, app, order, public_id, transaction)
        # 发送前失败四次后转人工（可重投）：账本页「重发」复位原意图并立即投递一次。
        insert_row('game_player_order_fulfillment_entity', dict(id=941500906 if variant == 1 else 941500910 + variant - 2, order_id=order, application_id=app, player_id='941500102', area_id=941500002,
            account_id='941500202', amount=100, type=1, status=8, idempotency_key=f'purchase:{app}:{public_id}', failure_reason='not-sent-exhausted',
            next_retry_at=None, attempt_count=4, first_attempt_at=1700000000, pay_channel='网页支付', provider_transaction_id=transaction,
            items_json='[]', is_deleted=False))
    return dict(order=order, orderId=public_id)


def seed_webshop_unknown(insert_row, app, lost_ack, replay=False):
    """Result-unknown web-shop row (status 8, reason overdue: reconcile-only). With lost_ack=True the game server already granted the
    items but the acknowledgement was lost, so the receiver holds a receipt for the key; otherwise no receipt exists yet."""
    order, ledger, public_id, suffix = (941500408, 941500907, 'Business webshop unknown', '') if lost_ack else (941500409, 941500908, 'Business webshop unknown 2', '-2')
    if replay:
        order, ledger, public_id, suffix = 941500414, 941500913, 'Business webshop replay', '-replay'
    content = snapshot_content()
    key = f'purchase:{app}:{public_id}'
    insert_row('game_player_order_entity', dict(id=order, application_id=app, area_id=941500002, player_id='941500102', account_id='941500202',
        order_id=public_id, amount=100, status=2, content=content, product_id='941500501',
        pay_channel='网页支付', channel='聚支付平台', platform='web', source_package_id=WEB_SHOP_PACKAGE, effective_package_id=WEB_SHOP_PACKAGE,
        provider_transaction_id='webshop-unknown-txn' + suffix, currency='CNY', is_sandbox=True, is_deleted=False, created_time=1700000000))
    seed_confirmed_payment(insert_row, app, order, public_id, 'webshop-unknown-txn' + suffix)
    insert_row('game_player_order_fulfillment_entity', dict(id=ledger, order_id=order, application_id=app, player_id='941500102', area_id=941500002,
        account_id='941500202', amount=100, type=1, status=8, idempotency_key=key, failure_reason='not-sent-exhausted' if replay else 'overdue',
        next_retry_at=None, attempt_count=2 if replay else 1, first_attempt_at=1699999998, last_attempt_at=1700000000,
        last_attempt_completed_at=1700000000,
        last_attempt_lease='99999999999999999999999999999999' if replay else None,
        consumed_negative_receipts='{"stale-denial":"1:88888888888888888888888888888888:1700000000"}' if replay else None,
        pay_channel='网页支付', provider_transaction_id='webshop-unknown-txn' + suffix,
        items_json='[]', is_deleted=False))
    return dict(order=order, orderId=public_id, idempotencyKey=key, lostAck=lost_ack, ledger=ledger)


def lost_ack_grant_url(receiver, body):
    """POST target on the isolated receiver that stands in for the grant whose acknowledgement was lost."""
    return receiver + '/B/game/api/req_player_send_item', json.dumps(body)


def webshop_notify_url(client, app, public_id, trade_no, money='1.00'):
    """Signed zlpay notify (GET) for the web-shop callback: sorted k=v pairs excluding sign/sign_type and empty values, MD5 with the package sign key."""
    import hashlib
    import urllib.parse
    params = {'pid': '1001', 'trade_no': trade_no, 'out_trade_no': public_id, 'type': 'alipay', 'name': 'Business webshop item', 'money': money,
              'trade_status': 'TRADE_SUCCESS', 'param': json.dumps({'RoleId': '941500102', 'AreaId': '941500002', 'ShopId': '941500501'}), 'sign_type': 'MD5'}
    raw = '&'.join(f'{key}={value}' for key, value in sorted(params.items()) if key not in ('sign', 'sign_type') and value != '') + WEB_SHOP_SIGN
    params['sign'] = hashlib.md5(raw.encode()).hexdigest()
    return f'{client}/{app}/{WEB_SHOP_PACKAGE}/NotifyWebShop?' + urllib.parse.urlencode(params)
