"""Fresh PostgreSQL + three hosts + Edge; never attaches to an existing deployment.
Run from any directory: python3 <Vue>/e2e/joint-fixtures.py --help.
"""
from pathlib import Path
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import argparse
import hashlib
import json
import os
import secrets
import shutil
import socket
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.request

from business_fixture_data import legacy_order_export, seed_reconciliation, write_reconciliation_receipt

REPO = Path(__file__).resolve().parents[2]


def lower(value):
    return {k[0].lower() + k[1:]: v for k, v in value.items()} if isinstance(value, dict) else value


def save(path, value):
    path.write_text(json.dumps(value, indent=2))
    path.chmod(0o600)


def free_port(allowed=None):
    for number in allowed or [0]:
        with socket.socket() as sock:
            try:
                sock.bind(('127.0.0.1', number))
            except OSError:
                continue
            return sock.getsockname()[1]
    raise RuntimeError('No isolated protocol-stub port is available')


class Fixture:
    def __init__(self, work):
        self.work = Path(work).resolve()
        self.c = json.loads((self.work / 'private.json').read_text())
        self.token = None

    def sql(self, statement):
        # The only writable database is the container created by this launcher.
        actual = subprocess.check_output(['docker', 'inspect', '--format', '{{index .Config.Labels "gfx.joint.owner"}}', self.c['container']], text=True).strip()
        if actual != self.c['owner']:
            raise RuntimeError('Isolated container ownership mismatch')
        return subprocess.check_output(['docker', 'exec', '-i', self.c['container'], 'psql', '-XAtq', '-U', 'joint', '-d', 'joint', '-v', 'ON_ERROR_STOP=1', '-c', statement], text=True).strip()

    def rows(self, query):
        result = self.sql('SELECT COALESCE(json_agg(t),\'[]\'::json) FROM (' + query + ') t')
        return json.loads(result)

    def api(self, route, body, app=None):
        headers = {'Content-Type': 'application/json'}
        if self.token:
            headers['Authorization'] = 'Bearer ' + self.token
        if app:
            headers['X-Application-Id'] = str(app)
        req = urllib.request.Request(self.c['env']['E2E_ADMIN_API_URL'] + '/api/' + route, json.dumps(body).encode(), headers)
        try:
            with urllib.request.urlopen(req, timeout=60) as response:
                value = lower(json.load(response))
        except urllib.error.HTTPError as error:
            raise RuntimeError(route + ' HTTP ' + str(error.code)) from None
        if value.get('code') != 0:
            raise RuntimeError(route + ' rejected code=' + str(value.get('code')) + ' message=' + str(value.get('message')))
        return lower(value.get('data'))

    def login(self):
        e = self.c['env']
        self.token = self.api('systemAuth/login', {'account': e['E2E_SUPERADMIN_ACCOUNT'], 'password': e['E2E_SUPERADMIN_PASSWORD']})['accessToken']

    def persist(self):
        save(self.work / 'private.json', self.c)

    def app(self, name, code):
        return self.api('application/add', {'name': name, 'code': code})['id']

    def role(self, code, usage, keys=None, predicate=None):
        where = predicate or 'key IN (' + ','.join(quote(k) for k in keys) + ')'
        ids = [r['id'] for r in self.rows('SELECT id FROM global_menu_entity WHERE is_enabled=true AND (' + where + ')')]
        if not ids or (keys and len(ids) != len(keys)):
            raise RuntimeError('Missing formal permissions for ' + code)
        self.api('role/add', {'id': '0', 'name': code, 'code': code, 'usage': usage, 'isEnabled': True, 'menuIdList': ids})
        return self.rows('SELECT id FROM role_entity WHERE code=' + quote(code))[0]['id']

    def account(self, account, roles=()):
        self.api('user/add', {'account': account, 'realName': account, 'accountType': 888, 'roleIdList': list(roles)})
        uid = self.rows('SELECT id FROM user_entity WHERE account=' + quote(account))[0]['id']
        password = self.api('user/resetPwd', {'id': str(uid)})['newPassword']
        return uid, password

    def grant(self, app, user, roles):
        self.api('applicationMember/grant', {'applicationId': app, 'userId': user, 'roleIds': list(roles)}, app)

    def insert(self, table, values):
        # Fill only required scalar columns without defaults, matching the existing isolated SQLite fixture.
        columns = self.rows('SELECT column_name,data_type FROM information_schema.columns WHERE table_name=' + quote(table) + " AND is_nullable='NO' AND column_default IS NULL")
        for col in columns:
            key, kind = col['column_name'], col['data_type']
            if key not in values:
                values[key] = False if kind == 'boolean' else ('' if kind in ('text', 'character varying', 'character') else 0)
        self.sql('INSERT INTO ' + table + ' (' + ','.join(values) + ') VALUES (' + ','.join(quote(v) for v in values.values()) + ')')

    def areas(self, app, label, count, receiver_port=9):
        self.api('gameAreaClassify/add', {'name': label + ' class', 'description': 'Isolated acceptance', 'httpManagerUrl': 'http://127.0.0.1:9'}, app)
        classify = self.rows('SELECT id FROM game_area_classify_entity WHERE application_id=' + str(app))[0]['id']
        for n in range(1, count + 1):
            self.api('gameArea/add', {'id': '0', 'name': f'{label}{n}', 'description': 'Isolated acceptance', 'classifyId': str(classify), 'httpManageUrl': f'http://127.0.0.1:{receiver_port}', 'onlineAdminApiPrefix': 'online/admin', 'tcpSocketUrl': 'tcp://127.0.0.1:9', 'webSocketUrl': 'ws://127.0.0.1:9', 'capacity': 100, 'creationTime': 1797000000, 'lastMaintenanceTime': 1797000000, 'serverVersion': '1.0', 'serverType': 'Game', 'isEnabled': True, 'serverStatus': 1, 'language': 0}, app)

    def zones(self, receiver_port):
        e = {}
        for label, count in [('A', 2), ('B', 1)]:
            app = self.app('Zones ' + label, 'ZONES' + label)
            e['E2E_ZONES_' + label] = str(app)
            self.areas(app, 'Zones ' + label, count, receiver_port)
            self.api('channelDefinition/add', {'name': 'Zones ' + label + ' channel', 'code': 'zones_' + label.lower(), 'description': 'Isolated acceptance', 'platformCode': 'all', 'isEnabled': True}, app)
            channel = self.rows('SELECT id FROM channel_definition_entity WHERE application_id=' + str(app))[0]['id']
            for n in range(1, 3):
                self.api('gameAppPackage/add', {'name': f'Zones {label} package {n}', 'packageName': f'com.zones.{label.lower()}{n}', 'platformCode': 'Android', 'platformName': 'Android', 'channelId': str(channel), 'packageKind': 1}, app)
        role = self.role('zones_operator', 1, predicate="key LIKE 'gameAreaEntity:%' OR key LIKE 'gameAreaProvision:%' OR key LIKE 'gameAreaMerge:%'")
        for label in ['OPERATOR', 'ZERO']:
            account = 'zones_' + label.lower()
            uid, password = self.account(account)
            e['E2E_ZONES_' + label + '_ACCOUNT'] = account
            e['E2E_ZONES_' + label + '_PASSWORD'] = password
            if label == 'OPERATOR':
                e['E2E_ZONES_OPERATOR_ID'] = str(uid)
                self.grant(int(e['E2E_ZONES_A']), uid, [role])
        platform = self.role('zones_account_admin', 0, predicate="key LIKE 'systemUser:%'")
        _, password = self.account('zones_account_only', [platform])
        e.update(E2E_ACCOUNT='zones_account_only', E2E_PASSWORD=password, E2E_ZONES_ISOLATED='1', E2E_ZONES_PRIVATE=str(self.work/'private.json'))
        return e

    def audit(self):
        e, apps = {}, []
        for label in ['A', 'B']:
            app = self.app('Audit UI ' + label, 'AUDITUI' + label)
            apps.append(app)
            e['E2E_AUDIT_' + label] = str(app)
            self.api('gameMailTemplateCategory/add', {'id': '0', 'name': 'Audit UI real write ' + label, 'description': 'Authorized audit acceptance write ' + label, 'isEnabled': True}, app)
        platform = self.role('auditui_platform', 0, ['globalLogOperation:page', 'globalLogOperation:export'])
        full = self.role('auditui_app_full', 1, ['systemLogOp:page', 'systemLogOp:export', 'gameMailEntity:page'])
        read = self.role('auditui_app_read', 1, ['systemLogOp:page', 'gameMailEntity:page'])
        restricted = self.role('auditui_app_restricted', 1, ['systemLogOp:page', 'systemLogOp:export'])
        for label, roles, app_role in [('BOTH', [platform], full), ('APP', [], read), ('GLOBAL', [platform], None), ('NONE', [], None), ('RESTRICTED', [], restricted)]:
            account = 'auditui_' + label.lower()
            uid, password = self.account(account, roles)
            for suffix, value in [('ACCOUNT', account), ('PASSWORD', password), ('USER', str(uid))]:
                e['E2E_AUDIT_' + label + '_' + suffix] = value
            if app_role:
                for app in apps:
                    self.grant(app, uid, [app_role])
        e['E2E_AUDIT_FULL_ROLE'] = str(full)
        for n, app in enumerate(apps):
            label = 'AB'[n]
            self.insert('log_operation_entity', dict(id=8141400000001+n, application_id=app, source_module='gameMail', event_scope='Application', display_title='AUDITUI-'+label+'-visible', action_name='AUDITUI-'+label+'-visible', message='AUDITUI-'+label+'-sensitive', request_param='AUDITUI-'+label+'-payload', log_date_time=1797100000, created_time=1797100000, is_deleted=False))
        for n, scope in enumerate(['Global', 'Unknown']):
            marker = 'AUDITUI-PLATFORM-visible' if n == 0 else 'AUDITUI-UNKNOWN-hidden'
            self.insert('system_log_operation_entity', dict(id=8141400000003+n, event_scope=scope, display_title=marker, action_name=marker, message='AUDITUI-PLATFORM-sensitive' if n == 0 else 'AUDITUI-UNKNOWN-sensitive', log_date_time=1797100000, created_time=1797100000, is_deleted=False))
        return e

    def audit_read(self):
        apps = [self.app('Audit Read ' + label, 'AUDITREAD' + label) for label in ['A', 'B']]
        role = self.role('audit_read', 1, ['systemLogOp:page', 'systemLogOp:export', 'gameMailEntity:page'])
        uid, password = self.account('audit_read')
        self.grant(apps[0], uid, [role])
        for n, marker in enumerate(['C412-A-visible', 'C412-B-hidden', 'C412-Unknown-hidden']):
            self.insert('log_operation_entity', dict(id=8141500000010+n, application_id=apps[n] if n < 2 else None, source_module='gameMail', event_scope='Application' if n < 2 else 'Unknown', display_title=marker, action_name=marker, message=marker, log_date_time=int(time.time()), created_time=int(time.time()), is_deleted=False))
        return dict(E2E_ACCOUNT='audit_read', E2E_PASSWORD=password, E2E_AUDIT_APPLICATION_ID=str(apps[0]))

    def business(self, receiver_port):
        apps = {label: self.app('Business ' + label, 'BUSINESS_' + label) for label in ['A', 'B']}
        roles = {kind: self.role('business_' + kind, 1, keys) for kind, keys in {
            'mail': ['gameMailEntity:page', 'gameMailEntity:detail', 'gameMailEntity:send'],
            'order': ['gamePlayerOrder:page', 'gamePlayerOrder:detail'],
            'mailPage': ['gameMailEntity:page', 'gameMailEntity:send'], 'orderPage': ['gamePlayerOrder:page'],
            'reconcile': ['gamePlayerOrderFulfillment:page','gamePlayerOrderFulfillment:resend'], 'export': ['gamePlayerOrder:export'], 'send': ['gamePlayerOrder:send']}.items()}
        user, password = self.account('business_acceptance')
        owner, owner_password = self.account('business_owner')
        template = self.rows("SELECT id FROM role_entity WHERE code='application_administrator'")[0]['id']
        self.grant(apps['B'], owner, [template])
        for label, kind in [('A', 'mail'), ('B', 'order')]:
            self.grant(apps[label], user, [roles[kind]])
        for n, label in enumerate(['A', 'B']):
            area, player = 941500001+n, 941500101+n
            self.insert('game_area_entity', dict(id=area, application_id=apps[label], name='Business area '+label, is_enabled=True, is_deleted=False, http_manage_url=f'http://127.0.0.1:{receiver_port}/{label}', fulfillment_api_prefix='game/api'))
            self.insert('game_player_entity', dict(id=player, area_id=area, user_id=941500201+n, name='Business player '+label, is_deleted=False, is_sandbox=True))
            self.insert('game_mail_entity', dict(id=941500301+n, application_id=apps[label], area_id=area, title='Business mail '+label, body='Isolated acceptance', status=0, player_id_list_json=json.dumps([str(player)]), is_all_post=False, expiration_time=int(time.time())+86400, is_deleted=False, attachments_json='[]'))
            # 订单分包列有正数 CHECK（ck_positive_effective_package_id）与 (application_id, 分包) 组合外键：先登记真实分包再写订单（与 application-business-acceptance.fixture.py 同口径）。
            self.insert('game_app_package_entity', dict(id=941500801+n, application_id=apps[label], name=label, package_name='business.base.'+label, is_enabled=True, is_deleted=False))
            self.insert('game_player_order_entity', dict(id=941500401+n, application_id=apps[label], area_id=area, player_id=str(player), account_id=str(941500201+n), order_id='Business order '+label, amount=100+n, status=2, content=json.dumps({'RewardsItem': [{'Id': 1, 'Count': 1}]}), product_id=str(941500501+n), source_package_id=941500801+n, effective_package_id=941500801+n, currency='CNY', pay_channel='acceptance', provider_transaction_id='business-'+label, is_sandbox=True, is_deleted=False, created_time=int(time.time())))
        self.insert('game_mail_entity', dict(id=941500303, application_id=apps['A'], area_id=941500001, title='Business cross recipient', body='Must reject', status=0, player_id_list_json='["941500102"]', is_all_post=False, is_deleted=False, attachments_json='[]'))
        self.insert('game_mail_entity', dict(id=941500304, application_id=apps['A'], area_id=941500001, title='Business followup mail', body='Valid followup', status=0, player_id_list_json='["941500101"]', is_all_post=False, expiration_time=int(time.time())+86400, is_deleted=False, attachments_json='[]'))
        self.insert('file_entity', legacy_order_export(self.work/'api/GameFrameX.Web.Api/wwwroot', apps['B']))
        self.c['business'] = dict(applications=apps, roles=roles, user=user)
        self.persist()
        return dict(E2E_BUSINESS_OWNER='business_owner', E2E_BUSINESS_OWNER_PASSWORD=owner_password, E2E_BUSINESS_ACCOUNT='business_acceptance', E2E_BUSINESS_PASSWORD=password, E2E_BUSINESS_PRIVATE=str(self.work/'private.json'))

    def operations(self):
        apps = {label: self.app('operations-edge-' + label, 'OPERATIONS_' + label) for label in ['A', 'B']}
        role = self.role('operations_read', 1, ['gameHome:overview', 'gameHome:onlineTrend', 'gameAreaEntity:page', 'gameMailTemplateCategoryEntity:page', 'gamePlayerOrder:page', 'gamePlayerOrder:detail', 'gamePlayerOrder:summary'])
        user, password = self.account('operations_read')
        self.grant(apps['A'], user, [role])
        for label in ['A', 'B']:
            self.areas(apps[label], 'Operations '+label, 2 if label == 'A' else 1)
            self.api('gameMailTemplateCategory/add', {'name': 'operations-'+label+'-marker', 'description': 'Isolated acceptance', 'isEnabled': True}, apps[label])
            areas = self.rows('SELECT id FROM game_area_entity WHERE application_id='+str(apps[label])+' ORDER BY id')
            package_id = 941600801 if label == 'A' else 941600802
            self.insert('game_app_package_entity', dict(id=package_id, application_id=apps[label], name=label, package_name='operations.base.'+label, is_enabled=True, is_deleted=False))
            for n in range(2 if label == 'A' else 1):
                self.insert('game_player_order_entity', dict(id=941600401+n+(10 if label == 'B' else 0), application_id=apps[label], area_id=areas[n]['id'], source_package_id=package_id, effective_package_id=package_id, currency='CNY', player_id='0', account_id='0', order_id='operations-order-'+(str(n) if label == 'A' else 'hidden'), amount=17 if label == 'A' else 99, status=2, content='{}', is_sandbox=True, is_deleted=False, created_time=int(time.time())))
        # 独立历史回归账号，沿用真实只读角色，避免影响原 operations_read 的单应用断言。
        env = dict(E2E_ACCOUNT='operations_read', E2E_PASSWORD=password, E2E_OPERATIONS_APPLICATION_ID=str(apps['A']), E2E_OPERATIONS_VISIBLE_MARKER='operations-A-marker', E2E_OPERATIONS_HIDDEN_MARKER='operations-B-marker')
        for scenario in ['back', 'forward', 'tab', 'reload', 'navigate', 'allowed', 'failure']:
            uid, secret = self.account('history_' + scenario)
            for app in apps.values():
                self.grant(app, uid, [role])
            env['E2E_HISTORY_' + scenario.upper() + '_ID'] = str(uid)
            env['E2E_HISTORY_' + scenario.upper() + '_PASSWORD'] = secret
        return env

    def normal(self, app, provision_port, merge_port, online_port):
        # Parameterized existing harness-data preparation; all writes use formal APIs.
        template = 'E2E 开服模板'
        self.api('gameAreaClassify/add', dict(name=template, description='Isolated regression fixture', httpManagerUrl=f'http://127.0.0.1:{provision_port}', dockerRegister='localhost', imageName='joint-test', containerNetName='joint-isolated'), app)
        classify = self.rows('SELECT id FROM game_area_classify_entity WHERE application_id='+str(app)+' AND name='+quote(template))[0]['id']
        names = ['E2E-区服一', 'E2E-区服二', 'Harness Target', 'Harness Source 1', 'Harness Source 2', template]
        for name in names:
            management_port = merge_port if name.startswith('Harness ') else online_port
            self.api('gameArea/add', dict(id='0', name=name, description='Isolated regression fixture', classifyId=str(classify), httpManageUrl=f'http://127.0.0.1:{management_port}', tcpSocketUrl='tcp://127.0.0.1:9', webSocketUrl='ws://127.0.0.1:9', capacity=100, creationTime=1797000000, lastMaintenanceTime=1797000000, serverVersion='1.0', serverType='Game', isEnabled=True, serverStatus=1, language=0, onlineAdminApiPrefix='online/admin', serverParams='{}', allowedPlayerProfile='[]', serverEvents='[]', accessControls='[]'), app)
        self.api('channelDefinition/add', dict(name='Harness official', code='harness_official', description='Isolated regression fixture', platformCode='all', isEnabled=True), app)
        channel = self.rows('SELECT id FROM channel_definition_entity WHERE application_id='+str(app)+" AND code='harness_official'")[0]['id']
        packages = []
        for package in ['com.e2e.pkg.alpha', 'com.e2e.pkg.beta', 'com.gameframex.e2e']:
            self.api('gameAppPackage/add', dict(name=package, packageName=package, platformCode='iOS', platformName='iOS', channelId=str(channel), packageKind=1), app)
            packages.append(self.rows('SELECT id FROM game_app_package_entity WHERE application_id='+str(app)+' AND package_name='+quote(package))[0]['id'])
        self.api('gameGoodsCatalogue/add', dict(id='0', name='Regression goods category', description='Isolated regression fixture'), app)
        category = self.rows('SELECT id FROM game_goods_catalogue_entity WHERE application_id='+str(app)+" AND name='Regression goods category'")[0]['id']
        self.api('gameGoods/add', dict(id='0', configId=10001, classifyId=str(category), name='Regression persistent goods', description='Isolated regression fixture'), app)
        self.api('gameRewardTemplateGroup/add', dict(name='Regression rewards', description='Isolated regression fixture', sort=1, isEnabled=True), app)
        self.insert('log_visit_entity', dict(id=9417000000001, application_id=app, source_module='gameArea', event_scope='Application', account=self.c['env']['E2E_ACCOUNT'], real_name='Isolated regression admin', controller_name='gameArea', action_name='page', display_title='Regression app visit', log_date_time=int(time.time()), created_time=int(time.time()), is_deleted=False))
        archived_time = int(time.time()) - 400 * 86400
        for index, table in enumerate(['system_log_visit_entity', 'system_log_operation_entity']):
            self.insert(table, dict(id=9417000000020+index, event_scope='Global', source_module='systemAuth', account=self.c['env']['E2E_ACCOUNT'], controller_name='systemAuth', action_name='gfx1216-archive-probe', display_title='gfx1216-archive-probe', log_date_time=archived_time, created_time=archived_time, is_deleted=False))
        return dict(E2E_SERVER_NAME=names[0], E2E_PACKAGE_A_ID=str(packages[0]), E2E_PACKAGE_B_ID=str(packages[1]), E2E_MERGE_TARGET_NAME='Harness Target', E2E_MERGE_SOURCE_NAMES=json.dumps(['Harness Source 1', 'Harness Source 2']), E2E_PROVISION_TEMPLATE_NAME=template, E2E_PROVISION_STUB_PORT=str(provision_port), E2E_CRUD_APPLICATION_ID=str(app))

    def control(self, args):
        if args == ['zone-snapshot']:
            print(json.dumps(dict(areas=self.rows('SELECT * FROM game_area_entity ORDER BY id'),
                                  plans=self.rows('SELECT * FROM game_area_merge_plan_entity ORDER BY id'),
                                  tasks=self.rows('SELECT * FROM game_time_job_entity ORDER BY id'),
                                  dispatches=(self.work/'receiver-paths.log').read_text().splitlines())))
        elif args == ['seed-reconciliation']:
            app = self.c['business']['applications']['B']
            save(self.work/'purchase-receipt.json', seed_reconciliation(self.insert, app))
            print('Synthetic receipt installed')
        elif len(args) == 3 and args[0] == 'switch':
            _, label, kind = args
            b = self.c['business']
            application = b['applications'][label]
            self.token = self.c['controlToken']
            self.api('applicationMember/revoke', dict(applicationId=application, userId=b['user'], roleIds=[]), application)
            self.grant(application, b['user'], [b['roles'][kind]])
        elif args == ['reject-next-shipment']:
            (self.work/'reject-next-shipment').touch()
        elif args == ['snapshot']:
            result = {key: self.rows(query) for key, query in {
                'mails': 'SELECT id,application_id,status FROM game_mail_entity ORDER BY id',
                'orders': 'SELECT id,application_id,status FROM game_player_order_entity ORDER BY id',
                'files': 'SELECT id,application_id,file_scope,source_module,file_path,file_name,suffix,url FROM file_entity ORDER BY id',
                'fulfillments': 'SELECT application_id,order_id,status,operator_id,type FROM game_player_order_fulfillment_entity ORDER BY id'}.items()}
            result['deliveries'] = json.loads((self.work/'deliveries.json').read_text())
            print(json.dumps(result))
        else:
            action, kind = args
            if action not in ['grant', 'revoke'] or kind not in ['send', 'export', 'orderPage', 'order', 'reconcile']:
                raise RuntimeError('Unsupported business fixture operation')
            b = self.c['business']
            # Dedicated machine fixture login; do not evict the browser owner's session.
            self.token = self.c['controlToken']
            self.api('applicationMember/'+action, dict(applicationId=b['applications']['B'], userId=b['user'], roleIds=[b['roles'][kind]]), b['applications']['B'])
            print('Formal membership '+action+' completed')


def quote(value):
    if value is None:
        return 'NULL'
    if isinstance(value, bool):
        return 'true' if value else 'false'
    if isinstance(value, (int, float)):
        return str(value)
    return "'" + str(value).replace("'", "''") + "'"


def receiver(work):
    records = []
    (work/'receiver-paths.log').write_text('')
    save(work/'deliveries.json', records)
    class Receiver(BaseHTTPRequestHandler):
        def log_message(self, *_):
            pass
        def do_POST(self):
            with (work/'receiver-paths.log').open('a') as log:
                print(self.path, file=log)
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
            if write_reconciliation_receipt(self, work, body):
                return
            roles = body.get('roles', [body.get('playerId')])
            allowed = {'/A/game/api/post_mail': [941500101], '/B/game/api/post_mail': [941500102], '/B/game/api/req_player_send_item': [941500102]}
            valid = self.path in allowed and roles == allowed[self.path]
            rejection = work/'reject-next-shipment'
            refused = valid and self.path.endswith('/req_player_send_item') and rejection.exists()
            if refused:
                rejection.unlink()
            if valid and not refused:
                row = dict(path=self.path, roles=roles)
                row.update({k: body[k] for k in ['title', 'productId', 'isSandbox'] if k in body})
                records.append(row)
                save(work/'deliveries.json', records)
            self.send_response(200 if valid else 400)
            self.send_header('Content-Type', 'application/json')
            self.end_headers()
            # 角色中心线协议：data 是回执 JSON 字符串，回显请求的意图键与公开单号，声明已持久发放。
            receipt = {'granted': True, 'final': True, 'receiptId': 'receipt-' + str(body.get('idempotencyKey')), 'committedAt': 1800000100,
                       'orderId': body.get('orderId'), 'idempotencyKey': body.get('idempotencyKey')}
            self.wfile.write(json.dumps({'code': 0 if valid and not refused else 400, 'message': '隔离接收端明确拒绝' if refused else '', 'data': json.dumps(receipt) if valid and not refused else None}).encode())
    server = ThreadingHTTPServer(('127.0.0.1', 0), Receiver)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    return server


def wait_http(process, url):
    deadline = time.monotonic()+180
    while time.monotonic() < deadline:
        if process.poll() is not None:
            raise RuntimeError('Host exited; inspect private runtime log')
        try:
            from urllib.parse import urlparse
            address = urlparse(url)
            with socket.create_connection((address.hostname, address.port), timeout=2):
                return
        except (OSError, TimeoutError):
            time.sleep(0.5)
    raise RuntimeError('Host readiness timed out: '+url)


def run(args):
    work = args.work.resolve()
    work.mkdir(mode=0o700, parents=True, exist_ok=False)
    work.chmod(0o700)
    owner = secrets.token_hex(12)
    ports = dict(zip(['APP', 'ADMIN_API', 'CLIENT_API', 'HUB_API', 'PG'], [free_port() for _ in range(5)]))
    if len(set(ports.values())) != 5:
        raise RuntimeError('Port allocation collision; create a new runtime')
    password = secrets.token_urlsafe(32)+'Aa1!'
    env = {f'E2E_{k}_URL': f'http://127.0.0.1:{v}' for k, v in ports.items() if k != 'PG'}
    env.update(E2E_ACCOUNT='joint_admin', E2E_PASSWORD=secrets.token_urlsafe(24)+'Aa1!', E2E_SUPERADMIN_ACCOUNT='superadmin', E2E_SUPERADMIN_PASSWORD=secrets.token_urlsafe(24)+'Aa1!', E2E_APPLICATION_NAME='Joint Regression', E2E_HEADLESS='1')
    config = dict(owner=owner, container='gfx-joint-'+owner, env=env)
    save(work/'private.json', config)
    processes, server, created = [], None, False
    summaries = []
    try:
        # Freeze sources before compilation. Other owners may continue editing the shared tree.
        subprocess.run(['rsync', '-a', '--exclude=node_modules', '--exclude=.vite', '--exclude=.e2e', '--exclude=dist', str(REPO/'GameFrameX.Admin.Unified.Vue')+'/', str(work/'vue')+'/'], check=True)
        # 只共享已安装的依赖，Vite 的预构建与配置缓存须由本栈独占。
        dependencies = work/'vue/node_modules'
        dependencies.mkdir()
        for package in (REPO/'GameFrameX.Admin.Unified.Vue/node_modules').iterdir():
            if package.name not in {'.vite', '.vite-temp'}:
                (dependencies/package.name).symlink_to(package, target_is_directory=package.is_dir())
        subprocess.run(['rsync', '-a', '--exclude=bin', '--exclude=obj', str(REPO/'GameFrameX.Admin.Unified.Api')+'/', str(work/'api')+'/'], check=True)
        hashes = {str(p.relative_to(work)): hashlib.sha256(p.read_bytes()).hexdigest() for folder in ['vue', 'api'] for p in (work/folder).rglob('*') if p.is_file() and 'node_modules' not in p.parts and '.codegraph' not in p.parts}
        save(work/'candidate.json', dict(files=hashes, capturedAt=time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime())))
        for host in ['Web', 'Client', 'Hub']:
            with (work/('build-'+host+'.log')).open('w') as log:
                subprocess.run(['dotnet', 'build', str(work/f'api/GameFrameX.{host}.Api/GameFrameX.{host}.Api.csproj'), '--nologo', '-m:1'], stdout=log, stderr=subprocess.STDOUT, check=True)
        with (work/'pg.private.log').open('w') as log:
            docker_env = dict(os.environ, POSTGRES_PASSWORD=password)
            subprocess.run(['docker', 'run', '-d', '--name', config['container'], '--label', 'gfx.joint.owner='+owner, '-p', f'127.0.0.1:{ports["PG"]}:5432', '-e', 'POSTGRES_USER=joint', '-e', 'POSTGRES_PASSWORD', '-e', 'POSTGRES_DB=joint', 'postgres:16-alpine'], env=docker_env, stdout=log, stderr=subprocess.STDOUT, check=True)
        created = True
        for _ in range(120):
            if subprocess.run(['docker', 'exec', config['container'], 'pg_isready', '-U', 'joint', '-d', 'joint'], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL).returncode == 0:
                break
            time.sleep(0.5)
        else:
            raise RuntimeError('Fresh PostgreSQL readiness timeout')
        host_env = dict(os.environ, DBTYPE='PostgreSQL', CONNECTIONSTRING=f'Host=127.0.0.1;Port={ports["PG"]};Database=joint;Username=joint;Password={password}', GAMEFRAMEX_ADMIN_INITIAL_ACCOUNT=env['E2E_ACCOUNT'], GAMEFRAMEX_ADMIN_INITIAL_PASSWORD=env['E2E_PASSWORD'], GFX_SUPERADMIN_INITIAL_PASSWORD=env['E2E_SUPERADMIN_PASSWORD'], JWTSettings__IssuerSigningKey=secrets.token_hex(32), GFX_U15_ACCEPTANCE='true', CORS_ORIGINS=env['E2E_APP_URL'], ASPNETCORE_ENVIRONMENT='Development', DOTNET_PROCESSOR_COUNT='2')
        host_env.pop('GFX_DISABLE_SCHEDULE', None)
        for host, key in [('Web', 'ADMIN_API'), ('Client', 'CLIENT_API'), ('Hub', 'HUB_API')]:
            folder = work/f'api/GameFrameX.{host}.Api'
            log = (work/(host+'.private.log')).open('w')
            proc = subprocess.Popen(['dotnet', f'bin/Debug/net10.0/GameFrameX.{host}.Api.dll'], cwd=folder, env=dict(host_env, ASPNETCORE_URLS=env['E2E_'+key+'_URL']), stdout=log, stderr=subprocess.STDOUT)
            processes.append(proc)
            wait_http(proc, env['E2E_'+key+'_URL'])
        vue = work/'vue'
        proc = subprocess.Popen(['node', 'node_modules/vite/bin/vite.js', '--host', '127.0.0.1', '--strictPort', '--port', str(ports['APP'])], cwd=vue, env=dict(os.environ, VITE_API_URL=env['E2E_ADMIN_API_URL'], VITE_OPEN='false'), stdout=(work/'Vue.log').open('w'), stderr=subprocess.STDOUT)
        processes.append(proc)
        wait_http(proc, env['E2E_APP_URL'])
        state = vue/'e2e/.e2e/state'
        state.mkdir(parents=True, exist_ok=True)
        save(state/'admin.json', dict(cookies=[], origins=[]))
        fixture = Fixture(work)
        def edge(name, files, overrides=None, setup=False, ignore=None):
            folder = work/'stages'/name
            folder.mkdir(parents=True)
            command = ['node', 'node_modules/@playwright/test/cli.js', 'test', *files]
            if not setup:
                command.extend(['--project=admin', '--no-deps'])
            if ignore:
                generated = vue/'joint.playwright.config.ts'
                generated.write_text("import config from './playwright.config';\nexport default {...config, projects: config.projects?.map(p => p.name === 'admin' ? {...p, testIgnore: ['**/*.setup.e2e.ts', '**/application-*.e2e.ts']} : p)};\n")
                command.extend(['--config', str(generated)])
            if name == 'normal' and args.normal_grep:
                command.extend(['--grep', args.normal_grep])
            environment = dict(os.environ)
            for key in list(environment):
                if key.startswith('E2E_'):
                    del environment[key]
            environment.update(env)
            environment.update(overrides or {})
            start = time.time()
            with (folder/'Edge.log').open('w') as log:
                result = subprocess.run(command, cwd=vue, env=environment, stdout=log, stderr=subprocess.STDOUT)
            report = vue/'e2e/.e2e/report.json'
            if report.exists():
                shutil.copy2(report, folder/'report.json')
                data = json.loads(report.read_text())
                stats = data.get('stats', {})
                cases = report_cases(data)
                for artifact in ['results', 'report']:
                    path = vue/'e2e/.e2e'/artifact
                    if path.exists():
                        shutil.move(str(path), folder/artifact)
                report.unlink()
            else:
                stats, cases = {}, []
            summary = dict(stage=name, exitCode=result.returncode, seconds=round(time.time()-start, 2), stats=stats, cases=cases)
            save(folder/'summary.json', summary)
            summaries.append(summary)
            save(work/'summary.json', aggregate(summaries))
            print(name+': '+json.dumps(stats)+' exit='+str(result.returncode), flush=True)
            return result.returncode
        selected = set(args.stages.split(',')) if args.stages else {'query', 'members', 'shell', 'zones', 'audit', 'audit-read', 'business', 'operations', 'normal'}
        # Each phase is executed once. Distinct accounts preserve intentional denied permissions.
        if 'query' in selected:
            edge('query', ['e2e/tests/application-query-isolation.e2e.ts'], {'E2E_QUERY_ISOLATED': '1'})
        if 'members' in selected:
            edge('members', ['e2e/tests/application-members.e2e.ts'], {'E2E_APPLICATION_MEMBERS_ISOLATED': '1'})
        if 'shell' in selected:
            edge('shell', ['e2e/tests/application-shell.e2e.ts'])
        if selected.intersection({'zones', 'business'}):
            server = receiver(work)
        if 'zones' in selected:
            fixture.login()
            edge('zones', ['e2e/tests/application-zone-acceptance.e2e.ts'], fixture.zones(server.server_port))
        if 'audit' in selected:
            fixture.login()
            edge('audit', ['e2e/tests/application-audit-ui.e2e.ts'], fixture.audit())
        if 'audit-read' in selected:
            fixture.login()
            edge('audit-read', ['e2e/tests/application-audit-read-isolation.e2e.ts'], fixture.audit_read())
        if 'business' in selected:
            fixture.login()
            business_env = fixture.business(server.server_port)
            # Keep the existing test's control path, with a runtime-only PostgreSQL adapter.
            # No tracked fixture or test is changed; candidate.json records the original source.
            adapter = vue/'e2e/tests/application-business-acceptance.fixture.py'
            adapter.write_text('import os, sys\nscript = '+repr(str(vue/'e2e/joint-fixtures.py'))+"\nos.execv(sys.executable, [sys.executable, script, 'control', *sys.argv[1:]])\n")
            fixture.c['controlToken'] = fixture.token
            fixture.persist()
            edge('business', ['e2e/tests/application-business-acceptance.e2e.ts'], business_env)
        if 'operations' in selected:
            fixture.login()
            edge('operations', ['e2e/tests/application-operations-read.e2e.ts', 'e2e/tests/application-history.e2e.ts'], fixture.operations())
        if 'normal' in selected:
            fixture.login()
            fixture.app(env['E2E_APPLICATION_NAME'], 'C415_HARNESS_A')
            setup = edge('normal-setup', ['--project=setup-admin'], setup=True)
            if setup == 0:
                fixture.login()
                app = fixture.rows('SELECT id FROM application_entity WHERE name='+quote(env['E2E_APPLICATION_NAME']))[0]['id']
                provision_port, merge_port = free_port(range(22200, 22300)), free_port()
                online_port = free_port()
                online = subprocess.Popen(['node', 'e2e/stubs/online-generic.mjs'], cwd=vue, env=dict(os.environ, ONLINE_GENERIC_STUB_PORT=str(online_port)), stdout=(work/'Online.log').open('w'), stderr=subprocess.STDOUT)
                processes.append(online)
                wait_http(online, f'http://127.0.0.1:{online_port}')
                env.update(fixture.normal(app, provision_port, merge_port, online_port))
                merge = subprocess.Popen(['node', 'e2e/stubs/server-merge.mjs'], cwd=vue, env=dict(os.environ, MERGE_STUB_PORT=str(merge_port)), stdout=(work/'Merge.log').open('w'), stderr=subprocess.STDOUT)
                processes.append(merge)
                wait_http(merge, f'http://127.0.0.1:{merge_port}')
            edge('normal', [], ignore='**/application-*.e2e.ts')
            if setup == 0:
                edge('crud', ['e2e/tests/application-crud-isolation.e2e.ts'])
        save(work/'summary.json', aggregate(summaries))
        return 1 if any(s['exitCode'] for s in summaries) else 0
    except Exception as error:
        save(work/'environment-error.json', dict(type=type(error).__name__, message=str(error), completedStages=[s['stage'] for s in summaries]))
        print('Environment/preparation error: '+str(error), flush=True)
        return 2
    finally:
        for proc in reversed(processes):
            proc.terminate()
            try:
                proc.wait(timeout=15)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait()
        if server:
            server.shutdown()
        if created:
            subprocess.run(['docker', 'stop', config['container']], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        print('Evidence: '+str(work)+' (private configuration and logs must not be published)', flush=True)


def report_cases(data):
    cases = []
    def collect(suites, parents=()):
        for suite in suites:
            path = parents + (suite['title'],)
            for spec in suite.get('specs', []):
                for test in spec.get('tests', []):
                    cases.append(dict(file=spec.get('file'), title=spec['title'], titlePath=list(path + (spec['title'],)), project=test.get('projectName'), status=test.get('status'), errors=[e.get('message', '') for r in test.get('results', []) for e in r.get('errors', [])]))
            collect(suite.get('suites', []), path)
    collect(data.get('suites', []))
    return cases


def aggregate(summaries):
    counts = {key: sum(s['stats'].get(key, 0) for s in summaries) for key in ['expected', 'unexpected', 'flaky', 'skipped']}
    cases = [dict(stage=s['stage'], **c) for s in summaries for c in s['cases']]
    keys = [(c['file'], tuple(c['titlePath']), c['project']) for c in cases]
    duplicates = [list(k) for k in set(keys) if keys.count(k) > 1]
    return dict(stats=counts, total=sum(counts.values()), duplicateCases=duplicates, stages=[{k: v for k, v in s.items() if k != 'cases'} for s in summaries], cases=cases)


def summarize(work):
    previous = json.loads((work/'summary.json').read_text())
    stages = []
    for stage in previous['stages']:
        folder = work/'stages'/stage['stage']
        stage['cases'] = report_cases(json.loads((folder/'report.json').read_text()))
        save(folder/'summary.json', stage)
        stages.append(stage)
    result = aggregate(stages)
    save(work/'summary.json', result)
    print(json.dumps({key: result[key] for key in ['stats', 'total', 'duplicateCases']}))


if __name__ == '__main__':
    if len(sys.argv) > 1 and sys.argv[1] == 'control':
        config_var = 'E2E_ZONES_PRIVATE' if sys.argv[2:] == ['zone-snapshot'] else 'E2E_BUSINESS_PRIVATE'
        Fixture(Path(os.environ[config_var]).parent).control(sys.argv[2:])
    else:
        parser = argparse.ArgumentParser(description=__doc__)
        parser.add_argument('--work', type=Path, required=True, help='New private runtime directory; must not exist')
        parser.add_argument('--stages', help='Comma-separated query,members,shell,zones,audit,audit-read,business,operations,normal; default all')
        parser.add_argument('--normal-grep', help='Filter normal regression only for a focused fixture check; omit for complete acceptance')
        parser.add_argument('--summarize', action='store_true', help='Rebuild counts and full-title identities from completed stage reports only; no deployment or tests')
        args = parser.parse_args()
        if args.stages and set(args.stages.split(',')) - {'query', 'members', 'shell', 'zones', 'audit', 'audit-read', 'business', 'operations', 'normal'}:
            parser.error('Unknown fixture stage')
        if args.summarize:
            summarize(args.work.resolve())
        else:
            sys.exit(run(args))
