import { waitForApiResponse, expectApiSuccess } from './api-response';
import * as XLSX from 'xlsx-js-style';
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, type APIResponse, type Page, type Response } from '@playwright/test';
import { test, type CreateAnonymousPage } from './anonymous';
import { readField } from './admin-stack';
import { navigateByMenu, renderedMenuLeaves, shot, signIn, selectTestApplication, currentApplicationRoot } from './helpers';

test.setTimeout(90_000);

const pageApis = new WeakMap<Page, { path: string; status: number; application?: string }[]>();
test.beforeEach(async ({ page }) => {
  const requests: { path: string; status: number; application?: string }[] = [];
  pageApis.set(page, requests);
  page.on('response', value => {
    const path = new URL(value.url()).pathname;
    if (path.startsWith('/api/')) requests.push({ path, status: value.status(), application: value.request().headers()['x-application-id'] });
  });
});
test.afterEach(async ({ page }) => {
  await shot(page, 'final-state');
  await test.info().attach('page-api-recorder', { body: JSON.stringify(pageApis.get(page)), contentType: 'application/json' });
});

const fixture = resolve('e2e/tests/application-business-acceptance.fixture.py');
function control(...args: string[]) {
  return execFileSync('python3', [fixture, ...args], { encoding: 'utf8' });
}
interface Snapshot {
  recharge: { amount: number }[];
  mails: { id: number; application_id: number; status: number }[];
  orders: { id: number; application_id: number; status: number }[];
  files: { id: number; application_id: number; file_scope: string; source_module: string; url: string }[];
  fulfillments: { application_id: number; order_id: number; operator_id: number; status: number; type: number; pay_channel: string; failure_reason: string | null; attempt_count: number }[];
  deliveries: { path: string; roles: number[]; title?: string; isSandbox?: boolean }[];
  webshopNotify: { status: number; body: string } | null;
}
const snapshot = (): Snapshot => JSON.parse(control('snapshot'));
function response(page: Page, path: string, method = 'POST') {
  return waitForApiResponse(page, path, method, undefined, 15_000);
}
async function success(value: Response) {
  await expectApiSuccess(value);
  expect(value.request().headers()['x-application-id']).toMatch(/^\d+$/);
  await test.info().attach('page-api', { body: JSON.stringify({ path: new URL(value.url()).pathname, status: value.status(), application: value.request().headers()['x-application-id'] }), contentType: 'application/json' });
}
async function selectBusinessApplication(page: Page, application: 'A' | 'B', identity?: 'operator' | 'owner') {
  // 默认应用的按钮权限在登录时已经加载。只取本次操作范围内最后一份权限响应。
  const permissions: Response[] = [];
  const capture = (value: Response) => {
    if (value.request().method() === 'GET' && new URL(value.url()).pathname === '/api/GlobalMenu/OwnButtonPermList') {
      permissions.push(value);
    }
  };
  page.on('response', capture);
  try {
    if (identity) {
      expect(process.env.E2E_BUSINESS_PRIVATE, '必须运行同前缀 fixture 创建独占栈，禁止复用现有服务').toBeTruthy();
      const account = identity === 'owner' ? process.env.E2E_BUSINESS_OWNER : process.env.E2E_BUSINESS_ACCOUNT;
      const password = identity === 'owner' ? process.env.E2E_BUSINESS_OWNER_PASSWORD : process.env.E2E_BUSINESS_PASSWORD;
      // 从应用选择页进入，避免把应用 A 的邮件路径带到仅授权订单的应用 B。
      await signIn(page, account!, password!, 'application', '/#/login?redirect=/platform/application/context');
    }
    await selectTestApplication(page, `Business ${application}`);
    expect(permissions.length, '本次登录或切换必须加载应用按钮权限').toBeGreaterThan(0);
    await success(permissions[permissions.length - 1]);
  } finally {
    page.off('response', capture);
  }
}
async function mail(page: Page) {
  const pending = response(page, 'GameMail/Page');
  await navigateByMenu(page, '邮件', '内容运营');
  await success(await pending);
  await expect(page.getByRole('row').filter({ hasText: 'Business mail A' })).toBeVisible();
  await expect(page.getByRole('row').filter({ hasText: 'Business mail B' })).toHaveCount(0);
}
async function orders(page: Page) {
  const pending = response(page, 'GamePlayerOrder/Page');
  await navigateByMenu(page, '玩家订单', '商业化');
  const value = await pending;
  await success(value);
  const body = await value.json();
  expect(JSON.stringify(body.data)).toContain('Business order B');
  expect(JSON.stringify(body.data)).not.toContain('Business order A');
  expect(body.data.total ?? body.data.Total).toBe(1);
  await expect(page.getByRole('row').filter({ hasText: 'Business order B' })).toBeVisible();
  await expect(page.getByRole('row').filter({ hasText: 'Business order A' })).toHaveCount(0);
}
async function withMembershipOwner(createAnonymousPage: CreateAnonymousPage, run: (revoke: (role: string) => Promise<void>) => Promise<void>) {
  const owner = await createAnonymousPage();
  try {
    await selectBusinessApplication(owner, 'B', 'owner');
    const row = owner.getByRole('row').filter({ hasText: process.env.E2E_BUSINESS_ACCOUNT! });
    await run(async roleName => {
      await navigateByMenu(owner, '应用成员', '系统');
      await row.getByRole('button', { name: `撤销 ${roleName}`, exact: true }).click();
      const revoked = response(owner, 'ApplicationMember/Revoke');
      const refreshed = response(owner, 'Application/MyList');
      await confirm(owner);
      const result = await revoked;
      await expectApiSuccess(result);
      expect((await refreshed).status()).toBe(200);
      await expect(owner.getByRole('combobox', { name: '选择应用', exact: true })).toBeEnabled();
      await shot(owner, 'member-role-revoked');
    });
  } finally {
    await owner.context().close();
  }
}

async function revokeInSecondSession(createAnonymousPage: CreateAnonymousPage, roleName: string) {
  await withMembershipOwner(createAnonymousPage, revoke => revoke(roleName));
}

async function confirm(page: Page) {
  await page.locator('.p-confirmdialog').getByRole('button', { name: /确定|确认|是/ }).click();
}

function sessionHeaders(response: Response) {
  const headers = response.request().headers();
  expect(headers.authorization).toBeTruthy();
  return { Authorization: headers.authorization, 'X-Application-Id': headers['x-application-id'] };
}

async function detailBoundary(page: Page, detail: Response, application: 'A' | 'B', otherId: string) {
  const headers = sessionHeaders(detail);
  const otherUrl = new URL(detail.url());
  // Use the query key emitted by the generated client.
  const key = [...otherUrl.searchParams.keys()].find(key => key.toLowerCase() === 'id')!;
  expect(key).toBeTruthy();
  otherUrl.searchParams.set(key, otherId);
  const cross = await page.request.get(otherUrl.href, { headers });
  expect(cross.status()).toBe(404);
  expect((await cross.json()).code).toBe(20000001);
  const ownRole = application === 'A' ? 'mail' : 'order';
  try {
    control('switch', application, ownRole + 'Page');
    const forbidden = await page.request.get(detail.url(), { headers });
    expect(forbidden.status()).toBe(403);
    expect((await forbidden.json()).code).toBe(20100004);
    await page.getByRole('dialog').getByRole('button', { name: '关闭', exact: true }).last().click();
    await selectBusinessApplication(page, application === 'A' ? 'B' : 'A');
    await selectBusinessApplication(page, application);
    if (application === 'A') await mail(page);
    else await orders(page);
    await expect(page.getByRole('button', { name: '详情', exact: true })).toHaveCount(0);
    await shot(page, application + '-detail-revoked');
    await test.info().attach('detail-boundary', { body: JSON.stringify({ own: detail.status(), crossApplication: cross.status(), withoutDetail: forbidden.status() }), contentType: 'application/json' });
  } finally {
    control('switch', application, ownRole);
  }
}

async function rejectedFile(response: APIResponse, status: number) {
  expect(response.status()).toBe(status);
  expect(response.headers()['content-disposition']).toBeUndefined();
  const bytes = await response.body();
  expect(response.headers()['location']).toBeUndefined();
  if (bytes.length) {
    expect(response.headers()['content-type']).toContain('json');
    const envelope = await response.json();
    expect(envelope.code).toBe(status === 403 ? 20100004 : 20000001);
    expect(envelope.data ?? null).toBeNull();
    expect(envelope.extras ?? null).toBeNull();
    expect(bytes.toString()).not.toMatch(/Business order|PK\u0003\u0004|UEsDB/);
  }
  return { url: response.url(), status, errorBodyBytes: bytes.length, errorBody: bytes.toString('utf8') };
}

function workbookText(path: string): string {
  const script = `
import sys
from xml.etree import ElementTree
from zipfile import ZipFile
with ZipFile(sys.argv[1]) as workbook:
    for name in workbook.namelist():
        if name == 'xl/sharedStrings.xml' or (name.startswith('xl/worksheets/') and name.endswith('.xml')):
            print(''.join(ElementTree.fromstring(workbook.read(name)).itertext()))
`;
  return execFileSync('python3', ['-c', script, path], { encoding: 'utf8' });
}

test('业务矩阵：同一账号 A 仅邮件，B 仅订单，切换后无残留菜单和危险按钮', async ({ page }) => {
  const initial = snapshot();
  await selectBusinessApplication(page, 'A', 'operator');
  expect(await renderedMenuLeaves(page)).not.toContain('玩家订单');
  expect((await renderedMenuLeaves(page)).filter(title => /收入|营收/.test(title))).toEqual([]);
  await mail(page);
  await expect(page.getByRole('row').filter({ hasText: 'Business mail A' }).getByRole('button', { name: '发送', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: '新增', exact: true })).toHaveCount(0);
  await shot(page, 'A-mail-only');
  await selectBusinessApplication(page, 'B');
  expect(await renderedMenuLeaves(page)).not.toContain('邮件');
  await orders(page);
  await expect(page.getByRole('button', { name: '导出', exact: true })).toHaveCount(0);
  await expect(page.getByRole('button', { name: '发货', exact: true })).toHaveCount(0);
  await shot(page, 'B-order-read-only');
  expect(snapshot()).toEqual(initial);
});

test('邮件查看含详情：无删除权限仍应可通过真实行按钮打开详情', async ({ page }) => {
  await selectBusinessApplication(page, 'A', 'operator');
  await mail(page);
  await shot(page, 'A-mail-detail-permission');
  const detailResp = response(page, 'GameMail/Detail', 'GET');
  const row = page.getByRole('row').filter({ hasText: 'Business mail A' });
  await row.getByRole('button', { name: '详情', exact: true }).click();
  const detail = await detailResp;
  await success(detail);
  const data = (await detail.json()).data;
  for (const key of ['title', 'body', 'areaId', 'playerIdListJson']) {
    await expect(page.getByRole('dialog')).toContainText(String(readField(data, key)));
  }
  expect(pageApis.get(page)?.filter(api => /game(Area|Goods)\/selectString/i.test(api.path))).toEqual([]);
  await shot(page, 'A-mail-detail');
  await detailBoundary(page, detail, 'A', '941500302');
});

test('邮件发送：A 本应用收件成功，引用 B 角色整批拒绝且不占发送权', async ({ page }) => {
  await selectBusinessApplication(page, 'A', 'operator');
  await mail(page);
  const before = snapshot();
  const sent = response(page, 'GameMail/Send');
  await page.getByRole('row').filter({ hasText: 'Business mail A' }).getByRole('button', { name: '发送', exact: true }).click();
  await confirm(page);
  await success(await sent);
  await expect.poll(() => snapshot().mails.find(row => row.id === 941500301)?.status).toBe(1);
  await expect(page.getByRole('row').filter({ hasText: 'Business mail A' }).getByRole('button', { name: '发送', exact: true })).toHaveCount(0);
  const delivered = snapshot();
  expect(delivered.deliveries.filter(row => row.path === '/A/game/api/post_mail')).toEqual([{ path: '/A/game/api/post_mail', roles: [941500101], title: 'Business mail A' }]);
  await shot(page, 'A-mail-sent');
  const originalUrl = page.url();
  const refreshed = response(page, 'GlobalMenu/OwnButtonPermList', 'GET');
  const refused = response(page, 'GameMail/Send');
  await page.getByRole('row').filter({ hasText: 'Business cross recipient' }).getByRole('button', { name: '发送', exact: true }).click();
  await confirm(page);
  const denied = await refused;
  expect(denied.status()).toBe(404);
  expect((await denied.json()).code).toBe(20000001);
  await success(await refreshed);
  await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toBeEnabled();
  expect(page.url()).toBe(originalUrl);
  await expect(page.getByRole('row').filter({ hasText: 'Business cross recipient' }).getByRole('button', { name: '发送', exact: true })).toBeVisible();
  const after = snapshot();
  expect(after.deliveries).toEqual(delivered.deliveries);
  expect(after.mails.find(row => row.id === 941500303)).toEqual(before.mails.find(row => row.id === 941500303));
  expect(after.mails.find(row => row.id === 941500302)).toEqual(before.mails.find(row => row.id === 941500302));
  expect(after.fulfillments).toEqual(before.fulfillments);
  await shot(page, 'A-cross-recipient-rejected');
  await test.info().attach('mail-queue-proof', { body: JSON.stringify(after), contentType: 'application/json' });
  const followup = response(page, 'GameMail/Send');
  await page.getByRole('row').filter({ hasText: 'Business followup mail' }).getByRole('button', { name: '发送', exact: true }).click();
  await confirm(page);
  await success(await followup);
  await expect.poll(() => snapshot().mails.find(row => row.id === 941500304)?.status).toBe(1);
  expect(snapshot().deliveries.at(-1)).toEqual({ path: '/A/game/api/post_mail', roles: [941500101], title: 'Business followup mail' });
  await shot(page, 'A-valid-send-after-rejection');
});

test('B 仅订单查看：表格与详情不依赖区服管理、渠道或平台动作', async ({ page }) => {
  await selectBusinessApplication(page, 'B', 'operator');
  await orders(page);
  await shot(page, 'B-order-table');
  const pending = response(page, 'GamePlayerOrder/Detail', 'GET');
  await page.getByRole('row').filter({ hasText: 'Business order B' }).getByRole('button', { name: '详情', exact: true }).click();
  const detail = await pending;
  await success(detail);
  const data = (await detail.json()).data;
  for (const key of ['id', 'orderId', 'amount', 'areaId', 'playerId', 'accountId', 'payChannel', 'productId']) {
    await expect(page.getByRole('dialog')).toContainText(String(readField(data, key)));
  }
  await expect(page.getByRole('dialog')).toContainText('1 x1');
  await shot(page, 'B-order-detail');
  await detailBoundary(page, detail, 'B', '941500401');
});

test('B 单独授予发货：页面执行成功且仅 B 发货账本及隔离游戏服收件', async ({ page }) => {
  control('grant', 'send');
  try {
    await selectBusinessApplication(page, 'B', 'operator');
    await orders(page);
    await expect(page.getByRole('button', { name: '导出', exact: true })).toHaveCount(0);
    const initial = snapshot();
    control('reject-next-shipment');
    const failure = response(page, 'GamePlayerOrder/Send');
    await page.getByRole('row').filter({ hasText: 'Business order B' }).getByRole('button', { name: '发货', exact: true }).click();
    await confirm(page);
    expect((await (await failure).json()).code).not.toBe(0);
    await expect(page.locator('.p-toast-message').filter({ hasText: '隔离接收端明确拒绝' })).toBeVisible();
    await expect(page.locator('.p-toast-message').filter({ hasText: '操作成功' })).toHaveCount(0);
    const rejected = snapshot();
    expect(rejected.fulfillments).toHaveLength(initial.fulfillments.length + 1);
    // 明确拒绝的人工补偿立即转人工（状态 8），失败原因带游戏服说明；订单与游戏服收件不变。
    expect(rejected.fulfillments.at(-1)).toMatchObject({ order_id: 941500402, status: 8 });
    expect(rejected.orders).toEqual(initial.orders);
    expect(rejected.deliveries).toEqual(initial.deliveries);
    await shot(page, 'B-shipment-explicit-refusal');
    const before = snapshot();
    const pending = response(page, 'GamePlayerOrder/Send');
    await page.getByRole('row').filter({ hasText: 'Business order B' }).getByRole('button', { name: '发货', exact: true }).click();
    await confirm(page);
    await success(await pending);
    await expect(page.locator('.p-toast-message').filter({ hasText: '操作成功' })).toBeVisible();
    await expect.poll(() => snapshot().fulfillments.length).toBe(before.fulfillments.length + 1);
    const after = snapshot();
    expect(after.fulfillments.at(-1)).toMatchObject({ order_id: 941500402, application_id: before.orders.find(row => row.id === 941500402)!.application_id, status: 2 });
    expect(after.fulfillments.at(-1)!.operator_id).toBeGreaterThan(0);
    expect(after.orders).toEqual(before.orders);
    expect(after.deliveries.at(-1)).toMatchObject({ path: '/B/game/api/req_player_send_item', roles: [941500102], isSandbox: true });
    await shot(page, 'B-shipment-success');
    await test.info().attach('shipment-queue-proof', { body: JSON.stringify(after), contentType: 'application/json' });
  } finally {
    control('revoke', 'send');
  }
});

test('B 导出正例后撤权：已下载对象重新访问拒绝，已有会话发货仍成功', async ({ page, createAnonymousPage }) => {
  control('grant', 'export');
  control('grant', 'send');
  try {
    await selectBusinessApplication(page, 'B', 'operator');
    await orders(page);
    await shot(page, 'B-export-granted');
    const download = page.waitForEvent('download');
    const exported = response(page, 'GamePlayerOrder/Export');
    await page.getByRole('button', { name: '导出', exact: true }).click();
    const file = await download;
    const exportResp = await exported;
    expect(exportResp.status()).toBe(200);
    const exportFileId = exportResp.headers()['x-export-file-id'];
    const exportDownloadPath = exportResp.headers()['x-export-download-path'];
    expect(exportFileId, '服务端必须持久化导出文件并返回 X-Export-File-Id').toMatch(/^\d+$/);
    expect(exportDownloadPath, '服务端必须返回受控重取路径').toBe(`/api/File/ExportDownload?id=${exportFileId}`);
    const headers = sessionHeaders(exportResp);
    const downloadUrl = new URL(exportDownloadPath, exportResp.url()).href;
    const legacy = snapshot().files.find(row => row.id === 941500601)!;
    expect(legacy).toMatchObject({ application_id: Number(headers['X-Application-Id']), file_scope: 'Application', source_module: 'gamePlayerOrder' });
    expect(legacy.url).toMatch(/^\/Upload\//);
    const legacyUrl = new URL(`/api/File/ExportDownload?id=${legacy.id}`, exportResp.url()).href;
    const staticUrl = new URL(legacy.url, exportResp.url()).href;
    const reDownloadBefore = await page.request.get(downloadUrl, { headers });
    expect(reDownloadBefore.status()).toBe(200);
    expect(reDownloadBefore.headers()['cache-control']).toBe('no-store');
    const bytes = await reDownloadBefore.body();
    const serverFile = test.info().outputPath('B-orders-server.xlsx');
    writeFileSync(serverFile, bytes);
    const uiFile = test.info().outputPath('B-orders.xlsx');
    await file.saveAs(uiFile);
    expect(bytes.equals(readFileSync(uiFile))).toBe(true);
    expect(bytes.length).toBeGreaterThan(0);
    const cells = workbookText(serverFile);
    const containsBusinessOrderB = cells.includes('Business order B');
    const containsBusinessOrderA = cells.includes('Business order A');
    expect(containsBusinessOrderB).toBe(true);
    expect(containsBusinessOrderA).toBe(false);
    const legacyBefore = await page.request.get(legacyUrl, { headers });
    expect(legacyBefore.status()).toBe(200);
    expect(await legacyBefore.text()).toBe('order\r\nHistorical Business order B\r\n');
    await rejectedFile(await page.request.get(new URL(`/Export/gamePlayerOrder/${exportFileId}.xlsx`, downloadUrl).href), 404);
    await revokeInSecondSession(createAnonymousPage, 'business_export');
    const rejected = [];
    for (const [url, status] of [[downloadUrl, 403], [legacyUrl, 403], [staticUrl, 404]] as const) {
      rejected.push(await rejectedFile(await page.request.get(url, { headers }), status));
    }
    const legacyFileRoute = new URL('/api/File/DownloadFile', exportResp.url()).href;
    rejected.push(await rejectedFile(await page.request.post(legacyFileRoute, { headers, data: { id: legacy.id } }), 403));
    const originalUrl = page.url();
    const refreshed = response(page, 'GlobalMenu/LoginMenuTree', 'GET');
    const listed = response(page, 'GamePlayerOrder/Page');
    await page.getByRole('button', { name: '查询', exact: true }).click();
    const legal = await listed;
    await success(legal);
    expect(legal.headers()['x-authorization-version']).toBeTruthy();
    expect(legal.headers()['x-authorization-version']).not.toBe(exportResp.headers()['x-authorization-version']);
    // 保留原导出写权限拒绝断言，直接重放旧申请；合法列表已经先触发 UI 重验。
    const denied = await page.request.post(exportResp.url(), { headers, data: exportResp.request().postDataJSON() });
    expect(denied.status()).toBe(403);
    expect((await denied.json()).code).toBe(20100004);
    await success(await refreshed);
    await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toBeEnabled();
    expect(page.url()).toBe(originalUrl);
    await expect(page.getByRole('row').filter({ hasText: 'Business order B' })).toBeVisible();
    await expect(page.getByRole('button', { name: '导出', exact: true })).toHaveCount(0);
    const before = snapshot();
    const pending = response(page, 'GamePlayerOrder/Send');
    await page.getByRole('row').filter({ hasText: 'Business order B' }).getByRole('button', { name: '发货', exact: true }).click();
    await confirm(page);
    const sent = await pending;
    await success(sent);
    const after = snapshot();
    expect(after.fulfillments).toHaveLength(before.fulfillments.length + 1);
    expect(after.deliveries).toHaveLength(before.deliveries.length + 1);
    expect(after.fulfillments.slice(0, -1)).toEqual(before.fulfillments);
    expect(after.fulfillments.at(-1)).toMatchObject({ order_id: 941500402, application_id: before.orders.find(row => row.id === 941500402)!.application_id, status: 2 });
    expect(after.deliveries.slice(0, -1)).toEqual(before.deliveries);
    expect(after.deliveries.at(-1)).toMatchObject({ path: '/B/game/api/req_player_send_item', roles: [941500102], isSandbox: true });
    const summary = { url: downloadUrl, status: reDownloadBefore.status(), bytes: bytes.length,
      sha256: createHash('sha256').update(bytes).digest('hex'), containsBusinessOrderB, containsBusinessOrderA,
      legacyBefore: { url: legacyUrl, status: legacyBefore.status() }, rejected, newExport: denied.status(),
      shipment: { status: sent.status(), code: (await sent.json()).code, ledgerAdded: after.fulfillments.length - before.fulfillments.length,
        deliveriesAdded: after.deliveries.length - before.deliveries.length, delivery: after.deliveries.at(-1) } };
    const summaryFile = test.info().outputPath('download.json');
    writeFileSync(summaryFile, JSON.stringify(summary, null, 2));
    await test.info().attach('download-summary', { path: summaryFile, contentType: 'application/json' });
    await shot(page, 'B-export-revoked-shipment-retained');
  } finally {
    control('revoke', 'export');
    control('revoke', 'send');
  }
});

for (const first of ['business_order', 'business_export'] as const) {
  test(`B 连续撤权：先撤 ${first}，按钮与菜单按第二次提交重新同步`, async ({ page, createAnonymousPage }) => {
    control('grant', 'orderPage');
    control('grant', 'send');
    control('grant', 'export');
    const events: { path: string; version: string; status: number }[] = [];
    try {
      await selectBusinessApplication(page, 'B', 'operator');
      await orders(page);
      const row = page.getByRole('row').filter({ hasText: 'Business order B' });
      await expect(page.getByRole('button', { name: '导出', exact: true })).toBeVisible();
      const details = response(page, 'GamePlayerOrder/Detail', 'GET');
      await row.getByRole('button', { name: '详情', exact: true }).click();
      const detail = await details;
      await success(detail);
      await expect(page.getByRole('dialog')).toBeVisible();
      page.on('response', res => {
        const path = new URL(res.url()).pathname.toLowerCase();
        if (path.startsWith('/api/')) events.push({ path, status: res.status(), version: res.headers()['x-authorization-version'] || '' });
      });
      await withMembershipOwner(createAnonymousPage, async revoke => {
        await revoke(first);
        // 只延后菜单请求的发起，按钮与菜单仍分别读取真实宿主返回的授权快照。
        let menuRequested!: () => void;
        const atMenu = new Promise<void>(done => { menuRequested = done; });
        let resume!: () => void;
        const secondCommitted = new Promise<void>(done => { resume = done; });
        await page.route('**/api/GlobalMenu/LoginMenuTree*', async route => {
          menuRequested();
          await secondCommitted;
          await route.continue();
        }, { times: 1 });
        try {
          const legal = response(page, 'GamePlayerOrder/Page');
          await page.getByRole('button', { name: '查询', exact: true, includeHidden: true }).evaluate(button => (button as HTMLButtonElement).click());
          await success(await legal);
          await atMenu;
          await revoke(first === 'business_order' ? 'business_export' : 'business_order');
        } finally {
          resume();
        }
      });
      await expect(page.getByRole('dialog')).toHaveCount(0);
      await expect(row.getByRole('button', { name: '详情', exact: true })).toHaveCount(0);
      await expect(page.getByRole('button', { name: '导出', exact: true })).toHaveCount(0);
      await expect(row.getByRole('button', { name: '发货', exact: true })).toBeEnabled();
      await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toContainText('Business B');
      const list = response(page, 'GamePlayerOrder/Page');
      await page.getByRole('button', { name: '查询', exact: true }).click();
      await success(await list);
      const versions = events.filter(event => event.path.endsWith('/ownbuttonpermlist')).map(event => event.version);
      expect(versions.length).toBeGreaterThanOrEqual(2);
      expect(versions[0]).toBeTruthy();
      expect(versions.at(-1)).not.toBe(versions[0]);
      expect(events.filter(event => event.path.endsWith('/loginmenutree')).at(-1)?.version).toBe(versions.at(-1));
      const enums = events.filter(event => event.path.endsWith('/enumdatalist'));
      expect(enums.length).toBeLessThanOrEqual(1);
      expect(events.some(event => event.status === 429)).toBe(false);
      const headers = sessionHeaders(detail);
      const forbiddenDetail = await page.request.get(detail.url(), { headers });
      expect(forbiddenDetail.status()).toBe(403);
      expect((await forbiddenDetail.json()).data).toBeNull();
      const deniedExport = await page.request.post(new URL('/api/GamePlayerOrder/Export', detail.url()).href, { headers, data: {} });
      expect(deniedExport.status()).toBe(403);
      expect((await deniedExport.json()).data).toBeNull();
      await shot(page, 'consecutive-revocations-settled');
    } finally {
      await test.info().attach('authorization-versions', { body: JSON.stringify(events), contentType: 'application/json' });
      control('grant', 'order');
      for (const role of ['export', 'send', 'orderPage']) control('revoke', role);
    }
  });
}

for (const closeFirst of [false, true]) {
  test(`B 详情撤权：${closeFirst ? '手动关闭详情后' : '详情仍打开时'}首个合法列表同步按钮、详情和选择器`, async ({ page, createAnonymousPage }) => {
  control('grant', 'orderPage');
  try {
    await selectBusinessApplication(page, 'B', 'operator');
    await orders(page);
    const row = page.getByRole('row').filter({ hasText: 'Business order B' });
    const detail = response(page, 'GamePlayerOrder/Detail', 'GET');
    await row.getByRole('button', { name: '详情', exact: true }).click();
    const detailResult = await detail;
    await success(detailResult);
    await expect(page.getByRole('dialog')).toBeVisible();
    await revokeInSecondSession(createAnonymousPage, 'business_order');
    if (closeFirst) await page.getByRole('dialog').getByRole('button', { name: '关闭', exact: true }).last().click();
    const listed = response(page, 'GamePlayerOrder/Page');
    // 模态详情遮住后台列表；触发同一已挂载查询按钮的原生点击，保留抽屉直至授权刷新。
    await page.getByRole('button', { name: '查询', exact: true, includeHidden: true }).evaluate(button => (button as HTMLButtonElement).click());
    await success(await listed);
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(row.getByRole('button', { name: '详情', exact: true })).toHaveCount(0);
    await expect(row).toBeVisible();
    const selector = page.getByRole('combobox', { name: '选择应用', exact: true });
    await expect(selector).toBeEnabled();
    await expect(selector).toContainText('Business B');
    await shot(page, 'B-detail-revoked-after-authorized-list');
    const denied = await page.request.get(detailResult.url(), { headers: sessionHeaders(detailResult) });
    expect(denied.status()).toBe(403);
    expect((await denied.json()).data).toBeNull();
    await selectBusinessApplication(page, 'A');
    await mail(page);
    await expect(page.getByRole('row').filter({ hasText: 'Business mail A' }).getByRole('button', { name: '详情', exact: true })).toBeVisible();
  } finally {
    control('grant', 'order');
    control('revoke', 'orderPage');
  }
});
}

test('运营员从玩家订单履约核对未知采购并保持零新发放', async ({ page }) => {
  control('grant', 'reconcile');
  try {
    const before = snapshot();
    await selectBusinessApplication(page, 'B', 'operator');
    await orders(page);
    control('seed-reconciliation');
    const listed = response(page, 'GamePlayerOrderFulfillment/Page');
    await page.getByRole('link', { name: '玩家订单履约', exact: true }).click();
    await success(await listed);
    const row = page.getByRole('row').filter({ hasText: '941500405' });
    await expect(row.getByRole('button', { name: '重发', exact: true })).toHaveCount(0);
    await row.getByRole('button', { name: '核对状态', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: '核对状态', exact: true });
    await dialog.locator('textarea').fill('复核合成接收凭证');
    const reconcile = response(page, 'GamePlayerOrderFulfillment/Resend');
    await dialog.getByRole('button', { name: '核对状态', exact: true }).click();
    const result = await reconcile;
    expect(result.request().postDataJSON()).toMatchObject({ reason: '复核合成接收凭证' });
    await success(result);
    await expect(dialog).toHaveCount(0);
    await expect(row.getByRole('button', { name: '核对状态', exact: true })).toHaveCount(0);
    await expect(row).toBeVisible();
    const after = snapshot();
    expect(after.fulfillments.find(item => item.order_id === 941500405)?.status).toBe(2);
    expect(after.orders.find(item => item.id === 941500405)?.status).toBe(3);
    expect(after.deliveries).toEqual(before.deliveries);
    await shot(page, 'purchase-reconciled-without-dispatch');
  } finally {
    control('revoke', 'reconcile');
  }
});

test('WebShop 订单进账本并发货：真实回调后账本出现网页支付行并恰一发放，未发送重试耗尽的待人工行经页面重发恰好发放一次', async ({ page }) => {
  test.skip(process.env.E2E_BUSINESS_CLIENT_API !== '1', '需独占栈启动 Client.Api（E2E_BUSINESS_CLIENT_API=1）承接真实回调');
  control('grant', 'reconcile');
  try {
    await selectBusinessApplication(page, 'B', 'operator');
    const before = snapshot();
    const grants = (state: Snapshot) => state.deliveries.filter(item => item.path === '/B/game/api/req_player_send_item').length;
    expect(before.fulfillments.filter(row => row.order_id === 941500406 || row.order_id === 941500407)).toEqual([]);
    // ① 真实回调打到独占 Client.Api：认领 → 账本占位 → 内联投递到隔离游戏服 → 回执结算；回调应答网关成功。
    control('seed-webshop');
    control('notify-webshop');
    await expect.poll(() => snapshot().fulfillments.find(row => row.order_id === 941500406)?.status).toBe(2);
    const settled = snapshot();
    const application = settled.orders.find(row => row.id === 941500406)!.application_id;
    expect(settled.fulfillments.find(row => row.order_id === 941500406)).toMatchObject({ application_id: application, type: 1, pay_channel: '网页支付', status: 2, attempt_count: 1 });
    expect(settled.orders.find(row => row.id === 941500406)!.status).toBe(3);
    expect(grants(settled)).toBe(grants(before) + 1);
    expect(settled.deliveries.at(-1)).toMatchObject({ path: '/B/game/api/req_player_send_item', roles: [941500102] });
    // 重复回调：网关重推不再发放，也不新增账本行。
    control('notify-webshop');
    const replayed = snapshot();
    expect(replayed.fulfillments.filter(row => row.order_id === 941500406)).toHaveLength(1);
    expect(grants(replayed)).toBe(grants(settled));
    // 已验签的同分包其他渠道、非整分回调均不得认领。奖励数量无效时只记录付款和待核查行。
    for (const scenario of ['channel', 'fractional']) {
      const rejection = JSON.parse(control('reject-webshop', scenario));
      expect(rejection.code).not.toBe(0);
      expect(rejection.transactions).toBe(0);
    }
    expect(JSON.parse(control('reject-webshop', 'invalid-rewards'))).toMatchObject({ code: 0, transactions: 1 });
    const rejected = snapshot();
    for (const orderId of [941500421, 941500422]) {
      expect(rejected.orders.find(row => row.id === orderId)?.status).toBe(1);
      expect(rejected.fulfillments.filter(row => row.order_id === orderId)).toHaveLength(0);
    }
    expect(rejected.fulfillments.find(row => row.order_id === 941500423)).toMatchObject({ status: 8, failure_reason: 'grant-spec-invalid' });
    expect(grants(rejected)).toBe(grants(settled));
    // ② 未发送重试耗尽的待人工行（not-sent-exhausted，可重投）：账本页可见，页面「重发」复位原意图并恰好发放一次。
    control('seed-webshop-review');
    // 不复用 orders()：它断言 B 只有 1 笔订单，而本用例为 B 追加了两笔网页商城订单。
    await navigateByMenu(page, '玩家订单', '商业化');
    const listed = response(page, 'GamePlayerOrderFulfillment/Page');
    await page.getByRole('link', { name: '玩家订单履约', exact: true }).click();
    await success(await listed);
    await expect(page.getByRole('row').filter({ hasText: '941500423' })).toContainText('订单内容不是奖励快照');
    await shot(page, 'webshop-invalid-rewards-review');
    const settledRow = page.getByRole('row').filter({ hasText: '941500406' });
    await expect(settledRow).toContainText('网页支付');
    await expect(settledRow).toContainText('发放成功');
    await expect(settledRow.getByRole('button', { name: '重发', exact: true })).toHaveCount(0);
    const reviewRow = page.getByRole('row').filter({ hasText: '941500407' });
    await expect(reviewRow).toBeVisible();
    await expect(reviewRow).toContainText('网页支付');
    await expect(reviewRow).toContainText('待人工');
    await shot(page, 'webshop-rows-on-ledger');
    const resend = response(page, 'GamePlayerOrderFulfillment/Resend');
    await reviewRow.getByRole('button', { name: '重发', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: '重发发货', exact: true });
    await dialog.locator('textarea').fill('区服已恢复，补发网页商城订单');
    await dialog.getByRole('button', { name: '重发', exact: true }).click();
    const result = await resend;
    expect(result.request().postDataJSON()).toMatchObject({ reason: '区服已恢复，补发网页商城订单' });
    await success(result);
    await expect.poll(() => snapshot().fulfillments.find(row => row.order_id === 941500407)?.status).toBe(2);
    const after = snapshot();
    expect(after.fulfillments.find(row => row.order_id === 941500407)).toMatchObject({ application_id: application, type: 1, pay_channel: '网页支付', status: 2, attempt_count: 5 });
    expect(after.orders.find(row => row.id === 941500407)!.status).toBe(3);
    expect(grants(after)).toBe(grants(settled) + 1);
    expect(after.deliveries.at(-1)).toMatchObject({ path: '/B/game/api/req_player_send_item', roles: [941500102] });
    await expect(reviewRow).toContainText('发放成功');
    await shot(page, 'webshop-review-row-resent');
    await test.info().attach('webshop-ledger-proof', { body: JSON.stringify({ notify: after.webshopNotify, fulfillments: after.fulfillments, deliveries: after.deliveries }), contentType: 'application/json' });
  } finally {
    control('revoke', 'reconcile');
  }
});

test('否定回执跨尝试重放不能再次解锁重发', async ({ page }) => {
  control('grant', 'reconcile');
  try {
    await selectBusinessApplication(page, 'B', 'operator');
    const before = snapshot();
    const grants = (state: Snapshot) => state.deliveries.filter(item => item.path === '/B/game/api/req_player_send_item').length;
    control('seed-webshop-unknown', 'replay');
    await navigateByMenu(page, '玩家订单', '商业化');
    const listed = response(page, 'GamePlayerOrderFulfillment/Page');
    await page.getByRole('link', { name: '玩家订单履约', exact: true }).click();
    const listing = await listed;
    await success(listing);
    const row = page.getByRole('row').filter({ hasText: '941500414' });
    await expect(row).toBeVisible();
    await shot(page, 'mixed-history-buttons');
    const payload = (await listing.json()).data;
    expect(payload.Items).toContainEqual(expect.objectContaining({ Id: '941500913', Disposition: 'reconcile-only' }));
    expect(JSON.stringify(payload)).not.toMatch(/consumedNegativeReceipts|stale-denial/i);
    await expect(row).not.toContainText('可重发');
    await expect(row).toContainText('待人工');
    await expect(row).toContainText('只能核对');
    await expect(row.getByRole('button', { name: '核对状态', exact: true })).toBeVisible();
    await expect(row.getByRole('button', { name: '重发', exact: true })).toHaveCount(0);
    const dialog = page.getByRole('dialog', { name: '核对状态', exact: true });
    const resendUrl = new URL(listing.url());
    resendUrl.pathname = '/api/GamePlayerOrderFulfillment/Resend';
    resendUrl.search = '';
    const mixed = snapshot();
    const denied = await page.request.post(resendUrl.href, { headers: sessionHeaders(listing), data: { id: '941500913', reason: '核对前尝试重发混合历史' } });
    expect((await denied.json()).code).toBe(70100004);
    expect(grants(snapshot())).toBe(grants(mixed));
    expect(mixed.fulfillments.find(item => item.order_id === 941500414)).toMatchObject({ status: 8, failure_reason: 'not-sent-exhausted' });
    for (let check = 0; check < 2; check++) {
      await row.getByRole('button', { name: '核对状态', exact: true }).click();
      await dialog.locator('textarea').fill('核对补发后的历史否定回执');
      const result = response(page, 'GamePlayerOrderFulfillment/Resend');
      await dialog.getByRole('button', { name: '核对状态', exact: true }).click();
      expect((await (await result).json()).code).toBe(70100004);
      await dialog.getByRole('button', { name: '取消', exact: true }).click();
      await requery(page);
      await expect(row).toContainText('只能核对');
      await expect(row.getByRole('button', { name: '重发', exact: true })).toHaveCount(0);
      const rejected = await page.request.post(resendUrl.href, { headers: sessionHeaders(listing), data: { id: '941500913', reason: '核对重放后尝试重发' } });
      expect((await rejected.json()).code).toBe(70100004);
      const current = snapshot();
      expect(current.fulfillments.find(item => item.order_id === 941500414)).toMatchObject({ status: 8, failure_reason: 'outcome-unknown', attempt_count: 2 });
      expect(grants(current)).toBe(grants(before) + 1);
    }
    await shot(page, 'negative-receipt-replay-reconcile-only');
  } finally {
    control('revoke', 'reconcile');
  }
});

test('结果不明禁止再投：overdue 行在账本页只能核对、重发接口被 70100004 拒绝且不改状态，核对后结算一次；未发送重试耗尽的行重发恰一次（无去重替身）', async ({ page }) => {
  control('grant', 'reconcile');
  try {
    await selectBusinessApplication(page, 'B', 'operator');
    const before = snapshot();
    const grants = (state: Snapshot) => state.deliveries.filter(item => item.path === '/B/game/api/req_player_send_item').length;
    // 丢回执的那次发放直接打到替身（无去重：记录收件并保存回执）；账本行是 overdue（只核对）。
    control('seed-webshop-unknown', 'lost-ack');
    const unknown = snapshot();
    expect(unknown.fulfillments.find(row => row.order_id === 941500408)).toMatchObject({ type: 1, status: 8, failure_reason: 'overdue', attempt_count: 1 });
    expect(grants(unknown)).toBe(grants(before) + 1);
    await navigateByMenu(page, '玩家订单', '商业化');
    const listed = response(page, 'GamePlayerOrderFulfillment/Page');
    await page.getByRole('link', { name: '玩家订单履约', exact: true }).click();
    const listing = await listed;
    await success(listing);
    const row = page.getByRole('row').filter({ hasText: '941500408' });
    await expect(row).toBeVisible();
    await expect(row).toContainText('待人工');
    await expect(row).toContainText('只能核对');
    await expect(row.getByRole('button', { name: '核对状态', exact: true })).toBeVisible();
    await expect(row.getByRole('button', { name: '重发', exact: true })).toHaveCount(0);
    await shot(page, 'unknown-overdue-reconcile-only');
    // 重发接口（不带 reconcileOnly）对结果不明的行返回 70100004，不改任何状态、不再发放。
    const resendUrl = new URL(listing.url());
    resendUrl.pathname = '/api/GamePlayerOrderFulfillment/Resend';
    resendUrl.search = '';
    const rejected = await page.request.post(resendUrl.href, { headers: sessionHeaders(listing), data: { id: '941500907', reason: '尝试重发结果不明的行' } });
    expect((await rejected.json()).code).toBe(70100004);
    const afterReject = snapshot();
    expect(afterReject.fulfillments.find(row => row.order_id === 941500408)).toMatchObject({ status: 8, failure_reason: 'overdue', attempt_count: 1 });
    expect(grants(afterReject)).toBe(grants(before) + 1);
    // 核对只查回执：替身回传丢回执那次的回执，结算一次，发放次数不变。
    const reconciled = response(page, 'GamePlayerOrderFulfillment/Resend');
    await row.getByRole('button', { name: '核对状态', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: '核对状态', exact: true });
    await dialog.locator('textarea').fill('核对丢回执的发放');
    await dialog.getByRole('button', { name: '核对状态', exact: true }).click();
    const result = await reconciled;
    expect(result.request().postDataJSON()).toMatchObject({ reason: '核对丢回执的发放', reconcileOnly: true });
    await success(result);
    await expect.poll(() => snapshot().fulfillments.find(row => row.order_id === 941500408)?.status).toBe(2);
    const settled = snapshot();
    expect(settled.orders.find(row => row.id === 941500408)?.status).toBe(3);
    expect(grants(settled)).toBe(grants(before) + 1);
    await expect(row).toContainText('发放成功');
    await shot(page, 'unknown-overdue-settled-by-reconcile');
    // 尚无回执的 overdue 行：核对查无记录，后端 70100004 在页面明确提示「结果不明，只能核对」，行保持 overdue。
    control('seed-webshop-unknown', 'no-receipt');
    await requery(page);
    const missing = page.getByRole('row').filter({ hasText: '941500409' });
    await expect(missing).toContainText('只能核对');
    await missing.getByRole('button', { name: '核对状态', exact: true }).click();
    await dialog.locator('textarea').fill('核对尚无回执的发放');
    const stillUnknown = response(page, 'GamePlayerOrderFulfillment/Resend');
    await dialog.getByRole('button', { name: '核对状态', exact: true }).click();
    expect((await (await stillUnknown).json()).code).toBe(70100004);
    await expect(page.locator('.p-toast-message').filter({ hasText: '只能核对' })).toBeVisible();
    // 被拒绝时对话框保持打开供操作者阅读提示；截图后取消关闭再继续。
    await expect(dialog).toBeVisible();
    expect(snapshot().fulfillments.find(row => row.order_id === 941500409)).toMatchObject({ status: 8, failure_reason: 'overdue' });
    expect(grants(snapshot())).toBe(grants(before) + 1);
    await shot(page, 'unknown-no-receipt-reconcile-prompt');
    await dialog.getByRole('button', { name: '取消', exact: true }).click();
    await expect(dialog).toHaveCount(0);
    // 未发送重试耗尽的行仍可重发：重发请求不带 reconcileOnly，恰好再发放一次。待人工行用变体 2（同一独占栈里上一条用例已消费变体 1）。
    control('seed-webshop-review', '2');
    await requery(page);
    const exhausted = page.getByRole('row').filter({ hasText: '941500410' });
    await expect(exhausted).toContainText('可重发');
    await expect(exhausted.getByRole('button', { name: '核对状态', exact: true })).toHaveCount(0);
    const initialRecharge = snapshot().recharge[0].amount;
    await shot(page, 'unsent-only-before');
    const resend = response(page, 'GamePlayerOrderFulfillment/Resend');
    await exhausted.getByRole('button', { name: '重发', exact: true }).click();
    const resendDialog = page.getByRole('dialog', { name: '重发发货', exact: true });
    await resendDialog.locator('textarea').fill('未发送重试耗尽后人工补发');
    await resendDialog.getByRole('button', { name: '重发', exact: true }).click();
    const resent = await resend;
    expect(resent.request().postDataJSON()).toMatchObject({ reason: '未发送重试耗尽后人工补发', reconcileOnly: false });
    await success(resent);
    await expect.poll(() => snapshot().fulfillments.find(row => row.order_id === 941500410)?.status).toBe(2);
    const afterResend = snapshot();
    expect(afterResend.fulfillments.find(row => row.order_id === 941500410)).toMatchObject({ status: 2, failure_reason: null, attempt_count: 5 });
    expect(grants(afterResend)).toBe(grants(before) + 2);
    expect(afterResend.deliveries.at(-1)).toMatchObject({ path: '/B/game/api/req_player_send_item', roles: [941500102] });
    expect(afterResend.orders.find(row => row.id === 941500410)?.status).toBe(3);
    expect(afterResend.recharge[0].amount).toBe(initialRecharge + 100);
    await requery(page);
    await expect(exhausted).toContainText('发放成功');
    await expect(exhausted.getByRole('button', { name: '重发', exact: true })).toHaveCount(0);
    await expect(exhausted.getByRole('button', { name: '核对状态', exact: true })).toHaveCount(0);
    // 已结算行不提供第二次点击。直接重放原请求走服务端幂等返回，不重复结算。
    const repeated = await page.request.post(resendUrl.href, { headers: sessionHeaders(listing), data: resent.request().postDataJSON() });
    expect((await repeated.json()).code).toBe(0);
    const finalState = snapshot();
    expect(grants(finalState)).toBe(grants(afterResend));
    expect(finalState.recharge[0].amount).toBe(initialRecharge + 100);
    await shot(page, 'not-sent-exhausted-resent-once');
    await test.info().attach('unknown-redelivery-proof', { body: JSON.stringify({ before: grants(before), after: afterResend.fulfillments.filter(row => [941500408, 941500409, 941500410].includes(row.order_id)), deliveries: afterResend.deliveries.filter(item => item.path === '/B/game/api/req_player_send_item') }), contentType: 'application/json' });
  } finally {
    control('revoke', 'reconcile');
  }
});

/** 账本页点击「查询」重新拉取列表，等待页面自身的分页请求成功。 */
async function requery(page: Page) {
  const listed = response(page, 'GamePlayerOrderFulfillment/Page');
  await page.getByRole('button', { name: '查询', exact: true }).click();
  await success(await listed);
}

async function loginBusinessOwner(page: Page) {
  await signIn(page, process.env.E2E_BUSINESS_OWNER!, process.env.E2E_BUSINESS_OWNER_PASSWORD!, 'application');
  await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toContainText('Business B');
}

test('账本导出仅包含当前应用的授权列并保留长标识', async ({ page }, info) => {
  control('seed-ledgers');
  try {
    await loginBusinessOwner(page);
    await orders(page);
    for (const [service, marker, count] of [['GamePlayerOrderFulfillment', 'delivery-ledger-', 13], ['GameAdvertisementReward', 'reward-ledger-', 12]] as const) {
      const listed = response(page, service + '/Page');
      if (service === 'GamePlayerOrderFulfillment') {
        await page.getByRole('link', { name: '玩家订单履约', exact: true }).click();
      } else {
        // 广告奖励账本是隐藏路由，无侧栏菜单。
        await page.goto(currentApplicationRoot(page) + '/clientDelivery/gameAdvertisementRewardEntity');
      }
      await success(await listed);
      await expect(page.getByRole('row').filter({ hasText: marker + 'B' })).toBeVisible();
      await expect(page.getByRole('row').filter({ hasText: marker + 'A' })).toHaveCount(0);
      const role = page.getByPlaceholder('请输入角色ID', { exact: true });
      const search = page.getByRole('button', { name: /^(查询|搜索)$/ });
      await role.fill('941500102');
      const filtered = response(page, service + '/Page');
      await search.click();
      await success(await filtered);
      const button = page.getByRole('button', { name: '导出', exact: true });
      await button.click();
      await expect(page.locator('.p-confirmdialog')).toContainText('1000');
      const exported = response(page, service + '/Export');
      const download = page.waitForEvent('download');
      await confirm(page);
      const result = await exported;
      expect(result.status()).toBe(200);
      expect(result.headers()['x-export-file-id']).toMatch(/^\d+$/);
      const request = result.request().postDataJSON();
      expect(request.columns).toHaveLength(count);
      expect(request.query.playerId).toBe('941500102');
      const file = info.outputPath(service + '.xlsx');
      await (await download).saveAs(file);
      const workbook = XLSX.read(readFileSync(file), { type: 'buffer' });
      const rows = XLSX.utils.sheet_to_json<unknown[]>(workbook.Sheets[workbook.SheetNames[0]], { header: 1 });
      expect(rows[0]).toEqual(request.columns.map((column: { header: string }) => column.header));
      expect(rows.flat()).toContain(marker + 'B');
      expect(rows.flat()).not.toContain(marker + 'A');
      if (service === 'GameAdvertisementReward') expect(rows.flat()).toContain('9007199254740993');
      await shot(page, service + '-export');
      await role.fill('941599999');
      const empty = response(page, service + '/Page');
      await search.click();
      await success(await empty);
      await button.click();
      const emptyExport = response(page, service + '/Export');
      await confirm(page);
      expect((await emptyExport).status()).toBe(204);
      await expect(page.getByText('没有数据可以导出', { exact: true })).toBeVisible();
      await page.getByRole('button', { name: '深色模式', exact: true }).click();
      await page.setViewportSize({ width: 390, height: 844 });
      await expect(button).toBeInViewport();
      await shot(page, service + '-compact');
      await page.setViewportSize({ width: 1440, height: 900 });
      await page.getByRole('button', { name: '深色模式', exact: true }).click();
    }
  } finally {
    control('clear-ledgers');
  }
});

test('订单与渠道导出按服务端授权过滤并保留客户端列序', async ({ page }, info) => {
  control('seed-export-channels');
  try {
    await loginBusinessOwner(page);
    await orders(page);
    for (const [service, marker] of [['GamePlayerOrder', 'Business order '], ['ChannelDefinition', 'Export channel ']] as const) {
      if (service === 'ChannelDefinition') {
        const listed = response(page, 'ChannelDefinition/Page');
        await navigateByMenu(page, '渠道定义', 'C 端交付');
        await success(await listed);
      }
      await expect(page.getByRole('row').filter({ hasText: marker + 'B' })).toBeVisible();
      const exported = response(page, service + '/Export');
      const download = page.waitForEvent('download');
      await page.getByRole('button', { name: '导出', exact: true }).click();
      const result = await exported;
      expect(result.status()).toBe(200);
      const file = info.outputPath(service + '.xlsx');
      await (await download).saveAs(file);
      const workbook = XLSX.read(readFileSync(file), { type: 'buffer' });
      const rows = XLSX.utils.sheet_to_json<unknown[]>(workbook.Sheets[workbook.SheetNames[0]], { header: 1 });
      const requested: { field: string; header: string }[] = result.request().postDataJSON().columns;
      const excluded = service === 'GamePlayerOrder' ? ['sourcePackageId', 'effectivePackageId', 'platform'] : [];
      expect(rows[0]).toEqual(requested.filter(column => !excluded.includes(column.field)).map(column => column.header));
      expect(rows.flat()).toContain(marker + 'B');
      expect(rows.flat()).not.toContain(marker + 'A');
      await shot(page, service + '-export');
    }
  } finally {
    control('clear-export-channels');
  }
});
