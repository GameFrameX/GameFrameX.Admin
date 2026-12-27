import json

def legacy_order_export(web_root, application_id):
    """Install a migrated local export in the disposable host before the browser logs in."""
    folder = web_root / 'Upload' / 'LegacyExport'
    folder.mkdir(parents=True, exist_ok=True)
    name = '941500601.csv'
    (folder / name).write_bytes(b'order\r\nHistorical Business order B\r\n')
    return dict(id=941500601, application_id=application_id, file_scope='Application',
                source_module='gameOrder', provider='local', file_path='Upload/LegacyExport',
                file_name='historical-orders', suffix='.csv', url='/Upload/LegacyExport/' + name,
                storage_config_id=None, is_deleted=False)


def seed_reconciliation(insert_row, app):
    """Create an undecided purchase and its read-only receipt in an isolated fixture."""
    order = 941500405
    insert_row('game_order_entity', dict(id=order, application_id=app, area_id=941500002, player_id='941500102',
        account_id='941500202', order_id='Business reconciliation', amount=101, status=2,
        content=json.dumps({'RewardsItem': [{'Id': 1, 'Count': 1}]}), sku=941500502, pay_channel='acceptance',
        provider_transaction_id='reconciliation', is_sandbox=1, is_deleted=False, created_time=1700000000))
    # 账本行键沿用公开单号；待核对行的重试时刻为 0，人工核对可以立即按键查回执。
    key = f'purchase:{app}:Business reconciliation'
    insert_row('game_order_fulfillment_entity', dict(id=941500905, order_id=order, application_id=app, player_id='941500102',
        area_id=941500002, account_id='941500202', amount=101, type=1, status=5, idempotency_key=key,
        next_retry_at=0, attempt_count=1, first_attempt_at=1700000000, pay_channel='acceptance', items_json='[]', is_deleted=0))
    return dict(orderId='Business reconciliation', idempotencyKey=key, granted=True, final=True,
                receiptId='receipt-941500905', committedAt=1700000100)


def write_reconciliation_receipt(handler, work, body):
    if handler.path == '/B/game/api/query_player_send_item':
        receipt = json.loads((work/'purchase-receipt.json').read_text())
        valid = body.get('orderId') == receipt['orderId'] and body.get('idempotencyKey') == receipt['idempotencyKey']
        handler.send_response(200)
        handler.send_header('Content-Type', 'application/json')
        handler.end_headers()
        handler.wfile.write(json.dumps({'code': 0 if valid else 1, 'data': json.dumps(receipt) if valid else None}).encode())
        return True
    return False
