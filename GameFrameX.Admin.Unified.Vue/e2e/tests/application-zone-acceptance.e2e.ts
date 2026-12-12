import { test, expect, type Page, type Response } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { navigateByMenu, shot } from './helpers';
import { readField } from './admin-stack';

test.use({ storageState: { cookies: [], origins: [] } });

test.afterEach(async ({ page }, info) => {
  if (info.status !== info.expectedStatus && !page.url().includes('/login')) {
    await shot(page, 'failure-actual-dom');
  }
});

function setting(name: string): string {
  const value = process.env[name];
  expect(value, `独占区服验收夹具缺少 ${name}`).toBeTruthy();
  return value!;
}
function response(page: Page, path: string): Promise<Response> {
  return page.waitForResponse(value => new URL(value.url()).pathname === `/api/${path}`);
}
async function login(page: Page, account: string, password: string): Promise<void> {
  expect(setting('E2E_ZONES_ISOLATED')).toBe('1');
  await page.goto('/#/login');
  await page.locator('#login-account').fill(account);
  await page.locator('#login-password').fill(password);
  const pending = response(page, 'systemAuth/login');
  await page.locator('.login-submit').click();
  expect((await (await pending).json()).code).toBe(0);
  await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toBeVisible();
}
async function select(page: Page, name: string): Promise<void> {
  const selector = page.getByRole('combobox', { name: '选择应用', exact: true });
  await selector.click();
  await page.getByRole('option', { name, exact: true }).click();
  await expect(selector).toContainText(name);
  await expect(selector).toBeEnabled();
}
async function areas(page: Page, application: string, names: string[]): Promise<void> {
  const pending = response(page, 'gameArea/page');
  if (await page.locator('.gameAreaEntity-container').isVisible()) {
    await page.locator('.gameAreaEntity-container').getByRole('button', { name: /^(查询|搜索)$/ }).click();
  } else {
    await navigateByMenu(page, '游戏区服', '区服');
  }
  const actual = await pending;
  expect(actual.request().headers()['x-application-id']).toBe(application);
  const envelope = await actual.json();
  expect(envelope.code).toBe(0);
  expect(readField(envelope.data, 'total')).toBe(names.length);
  const items = readField(envelope.data, 'items') as unknown[];
  expect(items.map(item => readField(item, 'name')).sort()).toEqual([...names].sort());
  await test.info().attach(`actual-area-response-${application}`, { body: JSON.stringify(envelope), contentType: 'application/json' });
  const table = page.locator('.gameAreaEntity-container');
  for (const name of names) await expect(table.getByRole('row').filter({ hasText: name })).toBeVisible();
  await expect(table).not.toContainText(application === setting('E2E_ZONES_A') ? 'Zones B1' : 'Zones A1');
  await test.info().attach(`areas-${application}`, { body: JSON.stringify(envelope), contentType: 'application/json' });
  await shot(page, `area-list-${application}`);
}

for (const kind of ['ZERO', 'PLATFORM'] as const) {
  test(`${kind}：零应用授权不泄露应用、区服名称或旧地址数据`, async ({ page }) => {
    const listed = response(page, 'application/myList');
    await login(page, setting(kind === 'ZERO' ? 'E2E_ZONES_ZERO_ACCOUNT' : 'E2E_ACCOUNT'), setting(kind === 'ZERO' ? 'E2E_ZONES_ZERO_PASSWORD' : 'E2E_PASSWORD'));
    const empty = (await (await listed).json()).data;
    expect(readField(empty, 'items')).toEqual([]);
    expect(readField(empty, 'total')).toBe(0);
    await expect(page.getByText('暂无已授权应用', { exact: true })).toBeVisible();
    for (const name of ['Zones A', 'Zones B', 'Zones A1', 'Zones A2', 'Zones B1']) await expect(page.locator('body')).not.toContainText(name);
    await expect(page.locator('.p-panelmenu a').filter({ hasText: '游戏区服' })).toHaveCount(0);
    await shot(page, `${kind.toLowerCase()}-no-application-names`);
    if (kind === 'PLATFORM') {
      const accounts = response(page, 'user/page');
      await navigateByMenu(page, '账号管理', '系统');
      expect((await (await accounts).json()).code).toBe(0);
      await expect(page.getByRole('row').filter({ hasText: setting('E2E_ZONES_OPERATOR_ACCOUNT') })).toBeVisible();
      await shot(page, 'platform-account-management-without-application-grants');
    }
    // 仅越权旧链接测试允许直达；正常业务导航始终通过真实菜单。
    await page.goto('/#/serverCenter/gameAreaEntity');
    await expect(page.locator('.gameAreaEntity-container')).toHaveCount(0);
    await shot(page, `${kind.toLowerCase()}-old-area-link-denied`);
  });
}

test('区服运维：A 两服、开服模板与合服源目标均不出现 B', async ({ page }) => {
  await login(page, setting('E2E_ZONES_OPERATOR_ACCOUNT'), setting('E2E_ZONES_OPERATOR_PASSWORD'));
  await select(page, 'Zones A');
  await areas(page, setting('E2E_ZONES_A'), ['Zones A1', 'Zones A2']);
  await page.reload();
  await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toContainText('Zones A');
  await areas(page, setting('E2E_ZONES_A'), ['Zones A1', 'Zones A2']);
  const templates = response(page, 'gameAreaProvision/templates');
  await navigateByMenu(page, '开服向导', '区服');
  const actual = await templates;
  expect(actual.request().headers()['x-application-id']).toBe(setting('E2E_ZONES_A'));
  const envelope = await actual.json();
  expect(envelope.code).toBe(0);
  expect(JSON.stringify(envelope.data)).not.toContain('Zones B1');
  const wizard = page.locator('.gameAreaProvision-container');
  await wizard.getByRole('combobox').first().click();
  await expect(page.getByRole('option', { name: 'Zones A1', exact: true })).toBeVisible();
  await expect(page.getByRole('option', { name: 'Zones B1', exact: true })).toHaveCount(0);
  await shot(page, 'A-provision-template-options');
  await page.keyboard.press('Escape');
  const plans = response(page, 'gameAreaMerge/page');
  await navigateByMenu(page, '合服', '区服');
  const planResponse = await plans;
  expect((await planResponse.json()).code).toBe(0);
  await page.locator('[data-testid="merge-page"]').getByRole('button', { name: '新建计划', exact: true }).click();
  const dialog = page.getByRole('dialog');
  await dialog.locator('#merge-target').click();
  const options = page.getByRole('listbox').filter({ visible: true }).getByRole('option');
  await expect(options).toHaveCount(2);
  await expect.poll(async () => (await options.allTextContents()).map(name => name.trim()).sort()).toEqual(['Zones A1', 'Zones A2']);
  await options.filter({ hasText: /^Zones A1$/ }).click();
  const sources = dialog.locator('.p-multiselect');
  await sources.click();
  await expect(options).toHaveText(['Zones A2']);
  await options.click();
  await page.keyboard.press('Escape');
  await expect(sources).toContainText('Zones A2');
  await shot(page, 'A-merge-source-target-options');

  const snapshot = () => JSON.parse(execFileSync('python3', ['e2e/joint-fixtures.py', 'control', 'zone-snapshot'], { encoding: 'utf8' }));
  const before = snapshot();
  const area = (name: string) => before.areas.find((row: { name: string }) => row.name === name).id;
  const headers = planResponse.request().headers();
  const denied = await page.request.post(new URL('/api/gameAreaMerge/add', planResponse.url()).href, {
    headers: { Authorization: headers.authorization, 'X-Application-Id': setting('E2E_ZONES_A') },
    data: { targetServerId: area('Zones A1'), sourceServerIds: [area('Zones B1')], reason: 'Isolated cross-application check' },
  });
  expect(denied.status()).toBe(404);
  const denial = await denied.json();
  expect(denial.code).toBe(20000001);
  const after = snapshot();
  expect(after).toEqual(before);
  await test.info().attach('cross-application-merge', { body: JSON.stringify({ status: denied.status(), code: denial.code, before, after }), contentType: 'application/json' });
});

test('双应用切换：真实响应晚到不可恢复 A 列表或总数，刷新保持 B', async ({ page }) => {
  await login(page, setting('E2E_SUPERADMIN_ACCOUNT'), setting('E2E_SUPERADMIN_PASSWORD'));
  await select(page, 'Zones A');
  // 当前仓库 TypeScript 5.3 不声明 Promise.withResolvers，门闩沿用现有 E2E 的兼容写法。
  let release!: () => void;
  const gate = new Promise<void>(resolve => { release = resolve; });
  let captured = false;
  await page.route('**/api/gameArea/page', async route => {
    if (route.request().headers()['x-application-id'] !== setting('E2E_ZONES_A')) return route.continue();
    const actual = await route.fetch();
    captured = true;
    await gate;
    await route.fulfill({ response: actual }).catch(() => undefined);
  });
  try {
    await navigateByMenu(page, '游戏区服', '区服');
    await expect.poll(() => captured).toBe(true);
    await select(page, 'Zones B');
    release();
    await areas(page, setting('E2E_ZONES_B'), ['Zones B1']);
    await page.reload();
    await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toContainText('Zones B');
    await areas(page, setting('E2E_ZONES_B'), ['Zones B1']);
    await shot(page, 'B-after-refresh-and-late-A-response');
  } finally { release(); await page.unroute('**/api/gameArea/page'); }
});

test('撤权：已打开区服页的下一次查询与旧链接失效，清空列表和计数', async ({ page, browser }) => {
  await login(page, setting('E2E_ZONES_OPERATOR_ACCOUNT'), setting('E2E_ZONES_OPERATOR_PASSWORD'));
  await select(page, 'Zones A');
  await areas(page, setting('E2E_ZONES_A'), ['Zones A1', 'Zones A2']);
  const oldUrl = page.url();
  const ownerContext = await browser.newContext({ baseURL: setting('E2E_APP_URL'), locale: 'zh-CN', storageState: { cookies: [], origins: [] } });
  const owner = await ownerContext.newPage();
  try {
    await login(owner, setting('E2E_SUPERADMIN_ACCOUNT'), setting('E2E_SUPERADMIN_PASSWORD'));
    await select(owner, 'Zones A');
    await navigateByMenu(owner, '应用成员', '系统');
    const row = owner.getByRole('row').filter({ hasText: setting('E2E_ZONES_OPERATOR_ACCOUNT') });
    await row.getByRole('button', { name: '撤销成员授权', exact: true }).click();
    const revoked = response(owner, 'applicationMember/revoke');
    await owner.locator('.p-confirmdialog:visible').getByRole('button', { name: /确定|确认/ }).click();
    expect((await (await revoked).json()).code).toBe(0);
    await expect(owner.getByRole('row').filter({ hasText: setting('E2E_ZONES_OPERATOR_ACCOUNT') })).toHaveCount(0);
    await shot(owner, 'owner-revoked-A-operator');
    const denied = response(page, 'gameArea/page');
    await page.locator('.gameAreaEntity-container').getByRole('button', { name: /^(查询|搜索)$/ }).click();
    const denial = await denied;
    expect(denial.status()).toBe(404);
    const denialEnvelope = await denial.json();
    expect(denialEnvelope.code).toBe(20000001);
    expect(JSON.stringify(denialEnvelope)).not.toContain('Zones A1');
    await test.info().attach('revoked-area-response', { body: JSON.stringify(denialEnvelope), contentType: 'application/json' });
    await expect(page.locator('.gameAreaEntity-container')).toHaveCount(0);
    await expect(page.locator('body')).not.toContainText('Zones A1');
    await expect(page.getByRole('button', { name: /导出/ })).toHaveCount(0);
    await shot(page, 'revoked-open-page-list-and-count-cleared');
    await page.goto(oldUrl);
    await page.reload();
    await expect(page.locator('.gameAreaEntity-container')).toHaveCount(0);
    await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toBeDisabled();
    for (const name of ['Zones A', 'Zones A1', 'Zones A2']) await expect(page.locator('body')).not.toContainText(name);
    await expect(page.locator('.p-panelmenu a').filter({ hasText: '游戏区服' })).toHaveCount(0);
    await shot(page, 'revoked-old-address-denied');
  } finally { await ownerContext.close(); }
});
