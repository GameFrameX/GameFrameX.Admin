import { execFileSync } from 'node:child_process';
import { resolve } from 'node:path';
import { test, expect, type Page, type Response } from '@playwright/test';
import { navigateByMenu, renderedMenuLeaves, shot } from './helpers';

test.use({ storageState: { cookies: [], origins: [] } });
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
  mails: { id: number; application_id: number; status: number }[];
  orders: { id: number; application_id: number; status: number }[];
  fulfillments: { application_id: number; order_id: number; operator_id: number; status: number; type: number }[];
  deliveries: { path: string; roles: number[]; title?: string; isSandbox?: boolean }[];
}
const snapshot = (): Snapshot => JSON.parse(control('snapshot'));
function response(page: Page, path: string) {
  return page.waitForResponse(value => new URL(value.url()).pathname.toLowerCase() === `/api/${path}`.toLowerCase(), { timeout: 15_000 });
}
async function success(value: Response) {
  expect(value.status()).toBe(200);
  expect((await value.json()).code).toBe(0);
  expect(value.request().headers()['x-application-id']).toMatch(/^\d+$/);
  await test.info().attach('page-api', { body: JSON.stringify({ path: new URL(value.url()).pathname, status: value.status(), application: value.request().headers()['x-application-id'] }), contentType: 'application/json' });
}
async function login(page: Page, application: 'A' | 'B') {
  expect(process.env.E2E_BUSINESS_PRIVATE, '必须运行同前缀 fixture 创建独占栈，禁止复用现有服务').toBeTruthy();
  await page.goto('/#/login');
  await page.locator('#login-account').fill(process.env.E2E_BUSINESS_ACCOUNT!);
  await page.locator('#login-password').fill(process.env.E2E_BUSINESS_PASSWORD!);
  const pending = response(page, 'systemAuth/login');
  await page.locator('.login-submit').click();
  expect((await (await pending).json()).code).toBe(0);
  await select(page, application);
}
async function select(page: Page, application: 'A' | 'B') {
  const selector = page.getByRole('combobox', { name: '选择应用', exact: true });
  await expect(selector).toBeVisible();
  await selector.click();
  const buttons = response(page, 'globalMenu/ownButtonPermList');
  await page.getByRole('option', { name: `Business ${application}`, exact: true }).click();
  await success(await buttons);
  await expect(selector).toContainText(`Business ${application}`);
  await expect(selector).toBeEnabled();
}
async function mail(page: Page) {
  const pending = response(page, 'gameMail/page');
  await navigateByMenu(page, '邮件', '内容运营');
  await success(await pending);
  await expect(page.getByRole('row').filter({ hasText: 'Business mail A' })).toBeVisible();
  await expect(page.getByRole('row').filter({ hasText: 'Business mail B' })).toHaveCount(0);
}
async function orders(page: Page) {
  const pending = response(page, 'gameOrder/page');
  await navigateByMenu(page, '游戏订单', '商业化');
  const value = await pending;
  await success(value);
  const body = await value.json();
  expect(JSON.stringify(body.data)).toContain('Business order B');
  expect(JSON.stringify(body.data)).not.toContain('Business order A');
  expect(body.data.total ?? body.data.Total).toBe(1);
  await expect(page.getByRole('row').filter({ hasText: 'Business order B' })).toBeVisible();
  await expect(page.getByRole('row').filter({ hasText: 'Business order A' })).toHaveCount(0);
}
async function confirm(page: Page) {
  await page.locator('.p-confirmdialog').getByRole('button', { name: /确定|确认|是/ }).click();
}

test('业务矩阵：同一账号 A 仅邮件，B 仅订单，切换后无残留菜单和危险按钮', async ({ page }) => {
  const initial = snapshot();
  await login(page, 'A');
  expect(await renderedMenuLeaves(page)).not.toContain('游戏订单');
  expect((await renderedMenuLeaves(page)).filter(title => /收入|营收/.test(title))).toEqual([]);
  await mail(page);
  await expect(page.getByRole('row').filter({ hasText: 'Business mail A' }).getByRole('button', { name: '发送', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: '新增', exact: true })).toHaveCount(0);
  await shot(page, 'A-mail-only');
  await select(page, 'B');
  expect(await renderedMenuLeaves(page)).not.toContain('邮件');
  await orders(page);
  await expect(page.getByRole('button', { name: '导出', exact: true })).toHaveCount(0);
  await expect(page.getByRole('button', { name: '发货', exact: true })).toHaveCount(0);
  await shot(page, 'B-order-read-only');
  expect(snapshot()).toEqual(initial);
});

test('邮件查看含详情：无删除权限仍应可通过真实行按钮打开详情', async ({ page }) => {
  await login(page, 'A');
  await mail(page);
  await shot(page, 'A-mail-detail-permission');
  const detailResp = response(page, 'gameMail/detail');
  const row = page.getByRole('row').filter({ hasText: 'Business mail A' });
  await row.getByRole('button', { name: '详情', exact: true }).click();
  await success(await detailResp);
  await expect(page.getByRole('dialog')).toContainText('Business mail A');
  await shot(page, 'A-mail-detail');
});

test('邮件发送：A 本应用收件成功，引用 B 角色整批拒绝且不占发送权', async ({ page }) => {
  await login(page, 'A');
  await mail(page);
  const before = snapshot();
  const sent = response(page, 'gameMail/send');
  await page.getByRole('row').filter({ hasText: 'Business mail A' }).getByRole('button', { name: '发送', exact: true }).click();
  await confirm(page);
  await success(await sent);
  await expect.poll(() => snapshot().mails.find(row => row.id === 941500301)?.status).toBe(1);
  await expect(page.getByRole('row').filter({ hasText: 'Business mail A' }).getByRole('button', { name: '发送', exact: true })).toHaveCount(0);
  const delivered = snapshot();
  expect(delivered.deliveries.filter(row => row.path === '/A/game/api/post_mail')).toEqual([{ path: '/A/game/api/post_mail', roles: [941500101], title: 'Business mail A' }]);
  await shot(page, 'A-mail-sent');
  const originalUrl = page.url();
  const refreshed = response(page, 'globalMenu/ownButtonPermList');
  const refused = response(page, 'gameMail/send');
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
  const followup = response(page, 'gameMail/send');
  await page.getByRole('row').filter({ hasText: 'Business followup mail' }).getByRole('button', { name: '发送', exact: true }).click();
  await confirm(page);
  await success(await followup);
  await expect.poll(() => snapshot().mails.find(row => row.id === 941500304)?.status).toBe(1);
  expect(snapshot().deliveries.at(-1)).toEqual({ path: '/A/game/api/post_mail', roles: [941500101], title: 'Business followup mail' });
  await shot(page, 'A-valid-send-after-rejection');
});

test('B 仅订单查看：表格与详情不依赖区服管理、渠道或平台动作', async ({ page }) => {
  await login(page, 'B');
  await orders(page);
  await shot(page, 'B-order-table');
  const pending = response(page, 'gameOrder/detail');
  await page.getByRole('row').filter({ hasText: 'Business order B' }).getByRole('button', { name: '详情', exact: true }).click();
  await success(await pending);
  await expect(page.getByRole('dialog')).toContainText('Business order B');
  await shot(page, 'B-order-detail');
});

test('B 单独授予发货：页面执行成功且仅 B 发货账本及隔离游戏服收件', async ({ page }) => {
  control('grant', 'send');
  try {
    await login(page, 'B');
    await orders(page);
    await expect(page.getByRole('button', { name: '导出', exact: true })).toHaveCount(0);
    const before = snapshot();
    const pending = response(page, 'gameOrder/send');
    await page.getByRole('row').filter({ hasText: 'Business order B' }).getByRole('button', { name: '发货', exact: true }).click();
    await confirm(page);
    await success(await pending);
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

test('B 导出正例后撤权：已下载对象重新访问拒绝，已有会话发货仍成功', async ({ page }) => {
  control('grant', 'export');
  control('grant', 'send');
  try {
    await login(page, 'B');
    await orders(page);
    await shot(page, 'B-export-granted');
    const download = page.waitForEvent('download');
    const exported = response(page, 'gameOrder/export');
    await page.getByRole('button', { name: '导出', exact: true }).click();
    const file = await download;
    const exportResp = await exported;
    expect(exportResp.status()).toBe(200);
    const exportFileId = exportResp.headers()['x-export-file-id'];
    const exportDownloadPath = exportResp.headers()['x-export-download-path'];
    expect(exportFileId, '服务端必须持久化导出文件并返回 X-Export-File-Id').toMatch(/^\d+$/);
    expect(exportDownloadPath, '服务端必须返回受控重取路径').toBe(`/api/file/exportDownload?id=${exportFileId}`);
    const authHeader = exportResp.request().headers()['authorization'];
    const appHeader = exportResp.request().headers()['x-application-id'];
    const apiOrigin = new URL(exportResp.url()).origin;
    // 撤权前：同一会话通过受控下载端点重取持久化导出文件成功，静态直链返回 404。
    const reDownloadBefore = await page.request.get(`${apiOrigin}${exportDownloadPath}`, {
      headers: { Authorization: authHeader, 'X-Application-Id': appHeader },
    });
    expect(reDownloadBefore.status()).toBe(200);
    expect(reDownloadBefore.headers()['cache-control']).toBe('no-store');
    const staticProbe = await page.request.get(`${apiOrigin}/Export/gameOrder/${exportFileId}.xlsx`);
    expect(staticProbe.status()).toBe(404);
    await file.saveAs(test.info().outputPath('B-orders.xlsx'));
    const cells = execFileSync('python3', ['-c', 'import sys,zipfile,xml.etree.ElementTree as E; z=zipfile.ZipFile(sys.argv[1]); print("\\n".join("".join(E.fromstring(z.read(n)).itertext()) for n in z.namelist() if n.endswith(".xml") and (n.startswith("xl/worksheets/") or n=="xl/sharedStrings.xml")))', test.info().outputPath('B-orders.xlsx')], { encoding: 'utf8' });
    expect(cells).toContain('Business order B');
    expect(cells).not.toContain('Business order A');
    control('revoke', 'export');
    // 撤权后：同一旧会话重取已生成的服务端导出文件必须立刻返回 403！
    const reDownloadAfter = await page.request.get(`${apiOrigin}${exportDownloadPath}`, {
      headers: { Authorization: authHeader, 'X-Application-Id': appHeader },
    });
    expect(reDownloadAfter.status()).toBe(403);
    const originalUrl = page.url();
    const deniedExport = response(page, 'gameOrder/export');
    const refreshed = response(page, 'globalMenu/loginMenuTree');
    await page.getByRole('button', { name: '导出', exact: true }).click();
    expect((await deniedExport).status()).toBe(403);
    await success(await refreshed);
    await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toBeEnabled();
    expect(page.url()).toBe(originalUrl);
    await expect(page.getByRole('row').filter({ hasText: 'Business order B' })).toBeVisible();
    await expect(page.getByRole('button', { name: '导出', exact: true })).toHaveCount(0);
    const before = snapshot();
    const pending = response(page, 'gameOrder/send');
    await page.getByRole('row').filter({ hasText: 'Business order B' }).getByRole('button', { name: '发货', exact: true }).click();
    await confirm(page);
    await success(await pending);
    expect(snapshot().fulfillments.length).toBe(before.fulfillments.length + 1);
    expect(snapshot().fulfillments.at(-1)).toMatchObject({ order_id: 941500402, application_id: before.orders.find(row => row.id === 941500402)!.application_id, status: 2 });
    expect(snapshot().deliveries.length).toBe(before.deliveries.length + 1);
    await shot(page, 'B-export-revoked-shipment-retained');
  } finally {
    control('revoke', 'export');
    control('revoke', 'send');
  }
});
