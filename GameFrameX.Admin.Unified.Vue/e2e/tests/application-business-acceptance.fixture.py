"""独占本地业务验收栈；使用独占回环 PostgreSQL 容器，授权通过正式 API。"""
from pathlib import Path
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import hashlib
import json
import os
import secrets
import psycopg
from psycopg.rows import dict_row
import socket
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.request
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'e2e'))
from business_fixture_data import legacy_order_export, seed_reconciliation, seed_webshop, seed_webshop_unknown, snapshot_content, snapshot_digest, webshop_notify_url, write_reconciliation_receipt

def lower(value):
    return {key[0].lower() + key[1:]: item for key, item in value.items()}

def api(config, route, body, application=None):
    headers = {'Content-Type': 'application/json'}
    if config.get('token'):
        headers['Authorization'] = 'Bearer ' + config['token']
    if application:
        headers['X-Application-Id'] = str(application)
    request = urllib.request.Request(config['api'] + '/api/' + route, json.dumps(body).encode(), headers)
    try:
        with urllib.request.urlopen(request, timeout=60) as response:
            result = lower(json.load(response))
    except urllib.error.HTTPError as error:
        raise RuntimeError(route + ' HTTP ' + str(error.code)) from None
    if result['code'] != 0:
        raise RuntimeError(route + ' code=' + str(result['code']))
    return result['data']

def database(config):
    parts = dict(field.split('=', 1) for field in os.environ['GFX_TEST_PG_CONNECTION_STRING'].split(';') if field)
    if parts['Host'] != '127.0.0.1' or int(parts['Port']) <= 1024 or parts['Port'] == '5432':
        raise RuntimeError('需要独占容器随机回环端口')
    return psycopg.connect(host=parts['Host'], port=parts['Port'], user=parts['Username'],
                           password=parts['Password'], dbname=parts['Database'], connect_timeout=10)

def snapshot(config):
    with database(config) as db:
        db.row_factory = dict_row
        return {name: [dict(row) for row in db.execute(query)] for name, query in {
            'mails': 'select id,application_id,status from game_mail_entity order by id',
            'recharge': 'select coalesce(all_recharge, 0) as amount from game_player_entity where id=941500102',
            'fulfillments': 'select application_id,order_id,status,operator_id,type,pay_channel,failure_reason,attempt_count from game_player_order_fulfillment_entity order by id',
            'orders': 'select id,application_id,status from game_player_order_entity order by id',
            'files': 'select id,application_id,file_scope,source_module,file_path,file_name,suffix,url from file_entity order by id',
        }.items()} | {'deliveries': json.loads(Path(config['deliveries']).read_text())} | {
            'webshopNotify': json.loads(Path(config['deliveries']).with_name('webshop-notify.json').read_text()) if Path(config['deliveries']).with_name('webshop-notify.json').exists() else None}

def command():
    config = json.loads(Path(os.environ['E2E_BUSINESS_PRIVATE']).read_text())
    if sys.argv[1] == 'snapshot':
        print(json.dumps(snapshot(config)))
        return
    action = sys.argv[1]
    if action in ('seed-export-channels', 'clear-export-channels'):
        with database(config) as db:
            for index, label in enumerate(('A', 'B')):
                identifier = 941501801 + index
                code = 'export-channel-' + label
                if action == 'clear-export-channels':
                    db.execute('delete from channel_definition_entity where id=%s and code=%s', [identifier, code])
                else:
                    insert(db, 'channel_definition_entity', dict(id=identifier, application_id=int(config['applications'][label]),
                        name='Export channel ' + label, code=code, scope=2, platform_code='all', is_enabled=True, is_deleted=False))
        return
    if action in ('seed-ledgers', 'clear-ledgers'):
        with database(config) as db:
            for index, label in enumerate(('A', 'B')):
                identifier = 941501701 + index
                if action == 'clear-ledgers':
                    db.execute('delete from game_player_order_fulfillment_entity where id=%s and idempotency_key=%s',
                               [identifier, 'delivery-ledger-' + label])
                    db.execute('delete from game_advertisement_reward_entity where id=%s and idempotency_key=%s',
                               [identifier, 'reward-ledger-' + label])
                    continue
                common = dict(id=identifier, area_id=941500001 + index, is_deleted=False, created_time=1700000000)
                insert(db, 'game_player_order_fulfillment_entity', dict(**common, application_id=int(config['applications'][label]),
                    order_id=941500401 + index, player_id='941500102', account_id=str(941500201 + index),
                    type=1, status=1, pay_channel='ledger', items_json='[]', idempotency_key='delivery-ledger-' + label))
                insert(db, 'game_advertisement_reward_entity', dict(**common, package_id=941500801 + index,
                    provider='TopOn', transaction_id='transaction-' + label, player_id='941500102',
                    user_id=9007199254740992 + index, idempotency_key='reward-ledger-' + label))
        return
    if action == 'seed-reconciliation':
        with database(config) as db:
            receipt = seed_reconciliation(lambda table, values: insert(db, table, values), int(config['applications']['B']))
        Path(config['deliveries']).with_name('purchase-receipt.json').write_text(json.dumps(receipt))
        return
    if action == 'reject-next-shipment':
        Path(config['deliveries']).with_name('reject-next-shipment').touch()
        return
    if action == 'seed-webshop' or action == 'seed-webshop-review':
        # 网页商城订单：未付款单等待真实回调，或明确拒绝耗尽的待人工账本行等待页面重发；可选第二个参数是待人工行的变体序号，
        # 同一独占栈里多条用例各用自己的待人工行（应用 + 公开单号唯一）。
        review = action == 'seed-webshop-review'
        variant = int(sys.argv[2]) if review and len(sys.argv) > 2 else 1
        with database(config) as db:
            seed_webshop(lambda table, values: insert(db, table, values), int(config['applications']['B']), review=review, variant=variant)
        return
    if action == 'seed-webshop-unknown':
        # 结果不明的网页商城行（overdue，只核对）：lost-ack 表示游戏服已发放但回执丢失（替身持有回执），no-receipt 表示尚无回执。
        with database(config) as db:
            seeded = seed_webshop_unknown(lambda table, values: insert(db, table, values), int(config['applications']['B']), sys.argv[2] in ('lost-ack', 'replay'), sys.argv[2] == 'replay')
        if seeded['lostAck']:
            # 模拟丢回执的那次发放：直接向隔离游戏服替身投递，替身记录收件并保存回执，供之后的核对查到。
            body = {'idempotencyKey': seeded['idempotencyKey'], 'orderId': seeded['orderId'], 'playerId': 941500102, 'grantDigest': hashlib.sha256(b'[]').hexdigest()}
            # 直连回环替身，绕过系统代理（urllib 默认读取 macOS 系统代理）。
            opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
            try:
                opener.open(urllib.request.Request(config['receiver'] + '/B/game/api/req_player_send_item', data=json.dumps(body).encode(), headers={'Content-Type': 'application/json'}), timeout=30).read()
            except urllib.error.HTTPError as error:
                raise RuntimeError('lost-ack grant rejected by receiver: HTTP ' + str(error.code) + ' ' + error.read().decode()) from None
        return
    if action == 'reject-webshop':
        scenario = sys.argv[2]
        application = int(config['applications']['B'])
        with database(config) as db:
            seeded = seed_webshop(lambda table, values: insert(db, table, values), application, scenario=scenario)
        url = webshop_notify_url(config['client'], application, seeded['orderId'], 'transaction-' + scenario,
                                 '1.009' if scenario == 'fractional' else '1.00')
        with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(url, timeout=30) as response:
            result = json.load(response)
        with database(config) as db:
            count = db.execute('select count(*) from game_player_order_channel_transaction_entity where provider_transaction_id=%s',
                               ('transaction-' + scenario,)).fetchone()[0]
        print(json.dumps({'code': result['code'], 'transactions': count}))
        return
    if action == 'notify-webshop':
        # 真实回调打到独占 Client.Api 的 NotifyWebShop；断言依据库内账本与隔离游戏服收件，这里只留档应答。
        url = webshop_notify_url(config['client'], config['applications']['B'], 'Business webshop', 'webshop-trade-1')
        try:
            with urllib.request.urlopen(urllib.request.Request(url), timeout=60) as response:
                result = {'status': response.status, 'body': response.read().decode()}
        except urllib.error.HTTPError as error:
            result = {'status': error.code, 'body': error.read().decode()}
        Path(config['deliveries']).with_name('webshop-notify.json').write_text(json.dumps(result))
        print('Webshop notify HTTP ' + str(result['status']))
        return
    if action == 'switch':
        # 切换该应用的成员角色：先撤销全部角色再授予目标角色，授权只走正式 API。
        label, kind = sys.argv[2:4]
        application = config['applications'][label]
        api(config, 'applicationMember/revoke', {'applicationId': application, 'userId': config['user'], 'roleIds': []}, application)
        api(config, 'applicationMember/grant', {'applicationId': application, 'userId': config['user'], 'roleIds': [config['roles'][kind]]}, application)
        print('Formal membership switch completed')
        return
    kind = sys.argv[2]
    api(config, 'applicationMember/' + action, {'applicationId': config['applications']['B'], 'userId': config['user'], 'roleIds': [config['roles'][kind]]}, config['applications']['B'])
    print('Formal membership ' + action + ' completed')

def port():
    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 0))
        return sock.getsockname()[1]

def wait_port(process, number):
    deadline = time.monotonic() + 120
    while time.monotonic() < deadline:
        if process.poll() is not None:
            raise RuntimeError('Isolated process exited; inspect private logs')
        try:
            with socket.create_connection(('127.0.0.1', number), timeout=1):
                return
        except OSError:
            time.sleep(.5)
    raise RuntimeError('Isolated process startup timeout')

def insert(db, table, values):
    metadata = db.execute("select column_name, data_type, is_nullable, column_default from information_schema.columns where table_schema='public' and table_name=%s", (table,))
    for name, kind, nullable, default in metadata:
        if name not in values and nullable == 'NO' and default is None:
            values[name] = '' if kind in ('character varying', 'text', 'character') else 0
        if kind == 'boolean' and values.get(name) is not None:
            values[name] = bool(values[name])
    columns = ','.join('"' + key + '"' for key in values)
    db.execute('insert into "' + table + '" (' + columns + ') values (' + ','.join('%s' for _ in values) + ')', list(values.values()))

def run():
    connection = os.environ['GFX_TEST_PG_CONNECTION_STRING']
    container = os.environ['E2E_POSTGRES_CONTAINER']
    endpoint = subprocess.check_output(['docker', 'port', container, '5432/tcp'], text=True).strip()
    if endpoint != '127.0.0.1:' + dict(field.split('=', 1) for field in connection.split(';') if field)['Port']:
        raise RuntimeError('连接串与独占容器不一致')
    with database({}) as db:
        if db.execute("select count(*) from pg_tables where schemaname='public'").fetchone()[0]:
            raise RuntimeError('独占栈需要空库')
    work = ROOT / 'e2e/.e2e' / ('business-' + secrets.token_hex(5))
    work.mkdir(parents=True, mode=0o700)
    print('Evidence:', work, flush=True)
    work.chmod(0o700)
    password = secrets.token_hex(24) + 'aA1!'
    api_port, ui_port = port(), port()
    config = {'api': f'http://127.0.0.1:{api_port}', 'ui': f'http://127.0.0.1:{ui_port}', 'deliveries': str(work / 'deliveries.json')}
    Path(config['deliveries']).write_text('[]')
    private = work / 'private.json'
    processes = []
    receiver = None
    try:
        # 正常游戏服协议替身只接受两条能力路由及已准备的测试角色；不接触支付商或真实玩家。
        records = []
        # 替身为已处理的发放保存回执（无去重：每次投递都记录收件）；核对按意图键从这里回查。
        receipts = {}
        class Receiver(BaseHTTPRequestHandler):
            def log_message(self, *_):
                pass
            def do_POST(self):
                if self.headers.get('Transfer-Encoding', '').lower() == 'chunked':
                    chunks = []
                    while True:
                        size = int(self.rfile.readline().split(b';', 1)[0], 16)
                        if size == 0:
                            while self.rfile.readline().strip():
                                pass
                            break
                        chunks.append(self.rfile.read(size))
                        self.rfile.read(2)
                    payload = b''.join(chunks)
                else:
                    payload = self.rfile.read(int(self.headers.get('Content-Length', '0')))
                body = lower(json.loads(payload))
                if self.path == '/B/game/api/query_player_send_item' and body.get('idempotencyKey') in receipts:
                    self.send_response(200)
                    self.send_header('Content-Type', 'application/json')
                    self.end_headers()
                    receipt = receipts[body.get('idempotencyKey')]
                    if body.get('orderId') == 'Business webshop replay':
                        receipt = dict(granted=False, final=True, committedAt=1700000000, receiptId='different-denial',
                                       orderId=body['orderId'], idempotencyKey=body['idempotencyKey'], grantDigest=body['grantDigest'])
                    self.wfile.write(json.dumps({'code': 0, 'data': json.dumps(receipt)}).encode())
                    return
                if write_reconciliation_receipt(self, work, body):
                    return
                if self.path == '/B/game/api/query_player_send_item':
                    # 查无记录：应答未落定的回执（granted=false, final=false），核对方据此还原原状态与原因，不投递。
                    unanswered = {'granted': False, 'final': False, 'receiptId': '', 'committedAt': 0,
                                  'grantDigest': body.get('grantDigest'), 'orderId': body.get('orderId'), 'idempotencyKey': body.get('idempotencyKey')}
                    self.send_response(200)
                    self.send_header('Content-Type', 'application/json')
                    self.end_headers()
                    self.wfile.write(json.dumps({'code': 0, 'data': json.dumps(unanswered)}).encode())
                    return
                roles = body.get('roles', [body.get('playerId')])
                allowed = {'/A/game/api/post_mail': [941500101], '/B/game/api/post_mail': [941500102], '/B/game/api/req_player_send_item': [941500102]}
                valid = self.path in allowed and roles == allowed[self.path]
                rejection = work/'reject-next-shipment'
                refused = valid and self.path.endswith('/req_player_send_item') and rejection.exists()
                if refused:
                    rejection.unlink()
                if valid and not refused:
                    record = {'path': self.path, 'roles': roles}
                    for key in ('title', 'productId', 'isSandbox'):
                        if key in body:
                            record[key] = body[key]
                    records.append(record)
                    Path(config['deliveries']).write_text(json.dumps(records))
                self.send_response(200 if valid else 400)
                self.send_header('Content-Type', 'application/json')
                self.end_headers()
                # 角色中心线协议：data 是回执 JSON 字符串，回显请求的意图键与公开单号，声明已持久发放。
                receipt = {'granted': True, 'final': True, 'receiptId': 'receipt-' + str(body.get('idempotencyKey')), 'committedAt': 1800000100,
                           'grantDigest': body.get('grantDigest'), 'orderId': body.get('orderId'), 'idempotencyKey': body.get('idempotencyKey')}
                if valid and not refused:
                    receipts[body.get('idempotencyKey')] = receipt
                self.wfile.write(json.dumps({'code': 0 if valid and not refused else 400, 'message': '隔离接收端明确拒绝' if refused else '', 'data': json.dumps(receipt) if valid and not refused else None}).encode())
        receiver = ThreadingHTTPServer(('127.0.0.1', 0), Receiver)
        threading.Thread(target=receiver.serve_forever, daemon=True).start()
        config['receiver'] = f'http://127.0.0.1:{receiver.server_port}'
        host = ROOT.parent / 'GameFrameX.Admin.Unified.Api/GameFrameX.Web.Api/bin/Debug/net10.0'
        config['binarySha256'] = hashlib.sha256((host / 'GameFrameX.Application.dll').read_bytes()).hexdigest()
        env = dict(os.environ, GFX_SUPERADMIN_INITIAL_PASSWORD=password, GFX_DISABLE_SCHEDULE='1', ASPNETCORE_ENVIRONMENT='Development', DOTNET_PROCESSOR_COUNT='2', CORS_ORIGINS=config['ui'])
        # 两个 API 宿主共用本栈临时签名配置，缺密钥时生产客户端会在发送前拒绝。
        api_environment = dict(env, GAMEFRAMEX_GAME_HTTP_SIGN_SECRET=secrets.token_hex(32))
        processes.append(subprocess.Popen(['dotnet', str(host / 'GameFrameX.Web.Api.dll'), '--DbType', 'PostgreSQL', '--ConnectionString', connection, '--urls', config['api']], cwd=host, env=api_environment, stdout=(work / 'Web.private.log').open('w'), stderr=subprocess.STDOUT))
        wait_port(processes[-1], api_port)
        config['token'] = lower(api(config, 'systemAuth/login', {'account': 'superadmin', 'password': password}))['accessToken']
        config['applications'] = {}
        for label in ('A', 'B'):
            config['applications'][label] = str(lower(api(config, 'application/add', {'name': 'Business ' + label, 'code': 'BUSINESS_' + label}))['id'])
        def role(name, keys):
            with database(config) as db:
                ids = [row[0] for row in db.execute('select id from global_menu_entity where is_enabled=true and key in (' + ','.join('%s' for _ in keys) + ')', keys)]
            if len(ids) != len(keys):
                raise RuntimeError('Missing formal menu keys for ' + name)
            api(config, 'role/add', {'id': '0', 'name': name, 'code': name, 'usage': 1, 'isEnabled': True, 'menuIdList': ids})
            with database(config) as db:
                return db.execute('select id from role_entity where code=%s', [name]).fetchone()[0]
        config['roles'] = {
            'mail': role('business_mail', ['gameMailEntity:page', 'gameMailEntity:detail', 'gameMailEntity:send']),
            'order': role('business_order', ['gamePlayerOrder:page', 'gamePlayerOrder:detail']),
            'mailPage': role('business_mail_page', ['gameMailEntity:page', 'gameMailEntity:send']),
            'orderPage': role('business_order_page', ['gamePlayerOrder:page']),
            'reconcile': role('business_reconcile', ['gamePlayerOrderFulfillment:page', 'gamePlayerOrderFulfillment:resend']),
            'export': role('business_export', ['gamePlayerOrder:export']),
            'send': role('business_send', ['gamePlayerOrder:send']),
        }
        account = 'business_' + secrets.token_hex(5)
        api(config, 'user/add', {'account': account, 'realName': 'Business acceptance', 'accountType': 888, 'roleIdList': []})
        with database(config) as db:
            config['user'] = str(db.execute('select id from user_entity where account=%s', [account]).fetchone()[0])
        owner_account = 'business_owner'
        api(config, 'user/add', {'account': owner_account, 'realName': owner_account, 'accountType': 888, 'roleIdList': []})
        with database(config) as db:
            owner_id = db.execute('select id from user_entity where account=%s', [owner_account]).fetchone()[0]
            template = db.execute("select id from role_entity where code='application_administrator'").fetchone()[0]
        owner_password = lower(api(config, 'user/resetPwd', {'id': str(owner_id)}))['newPassword']
        api(config, 'applicationMember/grant', {'applicationId': config['applications']['B'], 'userId': owner_id, 'roleIds': [template]}, config['applications']['B'])
        account_password = lower(api(config, 'user/resetPwd', {'id': config['user']}))['newPassword']
        for label, kind in [('A', 'mail'), ('B', 'order')]:
            api(config, 'applicationMember/grant', {'applicationId': config['applications'][label], 'userId': config['user'], 'roleIds': [config['roles'][kind]]}, config['applications'][label])
        with database(config) as db:
            if os.environ.get('E2E_BUSINESS_CLIENT_API') != '1':
                insert(db, 'file_entity', legacy_order_export(host / 'wwwroot', int(config['applications']['B'])))
            for index, label in enumerate(('A', 'B')):
                application = int(config['applications'][label])
                area, player = 941500001 + index, 941500101 + index
                insert(db, 'game_area_entity', {'id': area, 'application_id': application, 'name': 'Business area ' + label, 'is_enabled': 1, 'is_deleted': 0, 'http_manage_url': f'http://127.0.0.1:{receiver.server_port}/{label}', 'fulfillment_api_prefix': 'game/api'})
                insert(db, 'game_player_entity', {'id': player, 'area_id': area, 'user_id': 941500201 + index, 'name': 'Business player ' + label, 'is_deleted': 0, 'is_sandbox': 1})
                insert(db, 'game_mail_entity', {'id': 941500301 + index, 'application_id': application, 'area_id': area, 'title': 'Business mail ' + label, 'body': 'Isolated acceptance', 'status': 0, 'player_id_list_json': json.dumps([str(player)]), 'is_all_post': 0, 'expiration_time': int(time.time()) + 86400, 'is_deleted': 0, 'attachments_json': '[]'})
                if os.environ.get('E2E_BUSINESS_CLIENT_API') == '1':
                    continue
                insert(db, 'game_app_package_entity', {'id': 941500801 + index, 'application_id': application, 'name': label, 'package_name': 'business.base.' + label, 'is_enabled': True, 'is_deleted': False})
                insert(db, 'game_player_order_entity', {'source_package_id': 941500801 + index, 'effective_package_id': 941500801 + index, 'currency': 'CNY', ** {'id': 941500401 + index, 'application_id': application, 'area_id': area, 'player_id': str(player), 'account_id': str(941500201 + index), 'order_id': 'Business order ' + label, 'amount': 100 + index, 'status': 2, 'content': snapshot_content(), 'grant_digest': snapshot_digest(snapshot_content()), 'product_id': str(941500501 + index), 'pay_channel': 'acceptance', 'provider_transaction_id': 'business-' + label, 'is_sandbox': 1, 'is_deleted': 0, 'created_time': int(time.time())}})
            insert(db, 'game_mail_entity', {'id': 941500304, 'application_id': int(config['applications']['A']), 'area_id': 941500001, 'title': 'Business followup mail', 'body': 'Valid followup', 'status': 0, 'player_id_list_json': '["941500101"]', 'is_all_post': 0, 'expiration_time': int(time.time()) + 86400, 'is_deleted': 0, 'attachments_json': '[]'})
            # A 的持久化草稿引用 B 角色，验证发送前归属检查及零副作用。
            insert(db, 'game_mail_entity', {'id': 941500303, 'application_id': int(config['applications']['A']), 'area_id': 941500001, 'title': 'Business cross recipient', 'body': 'Must reject', 'status': 0, 'player_id_list_json': '["941500102"]', 'is_all_post': 0, 'is_deleted': 0, 'attachments_json': '[]'})
        # 独占 Client.Api 与 Web.Api 共用同一 PostgreSQL 库：网页商城回调（NotifyWebShop）在 Client.Api，由它认领订单并经统一投递器发货到隔离游戏服。
        # 它的后台循环会给本栈预置的已付订单补建账本行，只在显式要求时启动（E2E_BUSINESS_CLIENT_API=1），其余用例保持原环境。
        if os.environ.get('E2E_BUSINESS_CLIENT_API') == '1':
            client = ROOT.parent / 'GameFrameX.Admin.Unified.Api/GameFrameX.Client.Api/bin/Debug/net10.0'
            client_port = port()
            config['client'] = f'http://127.0.0.1:{client_port}'
            processes.append(subprocess.Popen(['dotnet', str(client / 'GameFrameX.Client.Api.dll'), '--DbType', 'PostgreSQL', '--ConnectionString', connection, '--urls', config['client']], cwd=client, env=api_environment, stdout=(work / 'Client.private.log').open('w'), stderr=subprocess.STDOUT))
            wait_port(processes[-1], client_port)
        private.write_text(json.dumps(config))
        private.chmod(0o600)
        vue = ROOT
        env.update(VITE_API_URL=config['api'], VITE_OPEN='false', E2E_APP_URL=config['ui'], E2E_ADMIN_API_URL=config['api'], E2E_BUSINESS_PRIVATE=str(private), E2E_BUSINESS_OWNER=owner_account, E2E_BUSINESS_OWNER_PASSWORD=owner_password, E2E_BUSINESS_ACCOUNT=account, E2E_BUSINESS_PASSWORD=account_password, E2E_BUSINESS_CLIENT_API=os.environ.get('E2E_BUSINESS_CLIENT_API', '0'))
        processes.append(subprocess.Popen(['node', str(ROOT / 'node_modules/vite/bin/vite.js'), '--host', '127.0.0.1', '--strictPort', '--port', str(ui_port)], cwd=vue, env=env, stdout=(work / 'Vue.log').open('w'), stderr=subprocess.STDOUT))
        wait_port(processes[-1], ui_port)
        arguments = ['node', str(ROOT / 'node_modules/@playwright/test/cli.js'), 'test', 'e2e/tests/application-business-acceptance.e2e.ts', '--project=admin', '--no-deps', '--workers=1', '--output=' + str(ROOT / 'e2e/.e2e/results' / work.name)]
        if os.environ.get('E2E_BUSINESS_GREP'):
            arguments.extend(['--grep', os.environ['E2E_BUSINESS_GREP']])
        result = subprocess.run(arguments, cwd=vue, env=env, stdout=(work / 'Edge.log').open('w'), stderr=subprocess.STDOUT)
        (work / 'snapshot.json').write_text(json.dumps(snapshot(config), indent=2))
        (work / 'candidate.json').write_text(json.dumps({'applicationBinarySha256': config['binarySha256'], 'testSha256': hashlib.sha256((vue / 'e2e/tests/application-business-acceptance.e2e.ts').read_bytes()).hexdigest(), 'exitCode': result.returncode}, indent=2))
        print('Evidence:', work, 'Edge exit:', result.returncode, flush=True)
        return result.returncode
    finally:
        private.unlink(missing_ok=True)
        for process in reversed(processes):
            process.terminate()
            try:
                process.wait(timeout=15)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()
        if receiver:
            receiver.shutdown()

if __name__ == '__main__':
    if len(sys.argv) > 1:
        command()
    else:
        sys.exit(run())
