import { test, expect, type Page } from '@playwright/test';
import * as XLSX from 'xlsx-js-style';
import { navigateByMenu, shot, renderedMenuLeaves } from './helpers';

test.use({ storageState: { cookies: [], origins: [] } });

function required(key: string): string {
  const value = process.env[`E2E_AUDIT_${key}`];
  if (!value) throw new Error(`Missing isolated audit fixture E2E_AUDIT_${key}`);
  return value;
}
async function login(page: Page, kind: string) {
  await page.goto('/#/login');
  await page.locator('#login-account').fill(kind === 'OWNER' ? process.env.E2E_SUPERADMIN_ACCOUNT! : required(`${kind}_ACCOUNT`));
  await page.locator('#login-password').fill(kind === 'OWNER' ? process.env.E2E_SUPERADMIN_PASSWORD! : required(`${kind}_PASSWORD`));
  const response = page.waitForResponse(value => value.url().includes('/api/systemAuth/login') && value.request().method() === 'POST');
  await page.locator('.login-submit').click();
  expect((await response).status()).toBe(200);
  await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toBeVisible();
}
async function selectApplication(page: Page, letter: 'A' | 'B') {
  await page.getByRole('combobox', { name: '选择应用', exact: true }).click();
  await page.getByRole('option', { name: `Audit UI ${letter}`, exact: true }).click();
  await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toContainText(`Audit UI ${letter}`);
  await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toBeEnabled();
}
async function auditPage(page: Page, scope: 'application' | 'global') {
  const endpoint = scope === 'application' ? 'logOperation' : 'globalLogOperation';
  const response = page.waitForResponse(value => value.url().includes(`/api/${endpoint}/page`) && value.request().method() === 'POST');
  await navigateByMenu(page, scope === 'application' ? '应用审计' : '全局审计', '审计');
  expect((await response).status()).toBe(200);
  await expect(page.getByRole('heading', { name: scope === 'application' ? '应用审计' : '全局审计', exact: true })).toBeVisible();
}
async function filter(page: Page, scope: 'application' | 'global', keyword = 'AUDITUI-') {
  await page.locator('.audit-page input').first().fill(keyword);
  const endpoint = scope === 'application' ? 'logOperation' : 'globalLogOperation';
  const response = page.waitForResponse(value => value.url().includes(`/api/${endpoint}/page`) && value.request().method() === 'POST');
  await page.getByRole('button', { name: '查询', exact: true }).click();
  const result = await response;
  expect(result.status()).toBe(200);
  expect(result.request().postDataJSON().searchKey).toBe(keyword);
  return result;
}
async function exportScope(page: Page, scope: 'application' | 'global', visible: string, hidden: string[], output: string) {
  const endpoint = scope === 'application' ? 'logOperation' : 'globalLogOperation';
  const response = page.waitForResponse(value => value.url().includes(`/api/${endpoint}/export`));
  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: '导出', exact: true }).click();
  const result = await response;
  expect(result.status()).toBe(200);
  expect(result.request().postDataJSON().searchKey).toBe('AUDITUI-');
  const file = await download;
  expect(await file.failure()).toBeNull();
  await file.saveAs(output);
  const book = XLSX.readFile(output);
  const content = book.SheetNames.map(name => XLSX.utils.sheet_to_csv(book.Sheets[name])).join('\n');
  expect(content).toContain(visible);
  for (const value of hidden) expect(content).not.toContain(value);
}

test('双审计：既有账号 A/B 切换、独立菜单、详情、过滤计数与真实下载', async ({ page }, info) => {
  await login(page, 'BOTH');
  await selectApplication(page, 'A');
  const menus = await renderedMenuLeaves(page);
  expect(menus).toContain('应用审计');
  expect(menus).toContain('全局审计');
  await auditPage(page, 'application');
  const a = await filter(page, 'application');
  expect(a.request().headers()['x-application-id']).toBe(required('A'));
  const table = page.locator('.audit-page .p-datatable-tbody');
  await expect(table).toContainText('AUDITUI-A-visible');
  await expect(table).not.toContainText('AUDITUI-B-visible');
  await expect(page.locator('.audit-count')).toHaveText('已授权范围内共 1 条');
  await expect(page.getByRole('button', { name: '清空', exact: true })).toHaveCount(0);
  await expect(page.getByRole('button', { name: '访问日志', exact: true })).toHaveCount(0);
  await table.getByRole('button', { name: '日志详情', exact: true }).click();
  await expect(page.getByRole('dialog')).toContainText('AUDITUI-A-sensitive');
  await expect(page.getByRole('dialog')).not.toContainText('AUDITUI-B-sensitive');
  await shot(page, 'application-a-authorized-details');
  await page.getByRole('dialog').getByRole('button', { name: /关闭|Close/ }).click();
  await exportScope(page, 'application', 'AUDITUI-A-sensitive', ['AUDITUI-B-sensitive', 'AUDITUI-PLATFORM-sensitive', 'AUDITUI-UNKNOWN-sensitive'], info.outputPath('application-a.xlsx'));
  await selectApplication(page, 'B');
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await auditPage(page, 'application');
  const b = await filter(page, 'application');
  expect(b.request().headers()['x-application-id']).toBe(required('B'));
  await expect(table).toContainText('AUDITUI-B-visible');
  await expect(table).not.toContainText('AUDITUI-A-visible');
  await shot(page, 'application-b-isolated');
  await exportScope(page, 'application', 'AUDITUI-B-sensitive', ['AUDITUI-A-sensitive', 'AUDITUI-PLATFORM-sensitive'], info.outputPath('application-b.xlsx'));
  await auditPage(page, 'global');
  const global = await filter(page, 'global');
  expect(global.request().headers()['x-application-id']).toBeUndefined();
  await expect(table).toContainText('AUDITUI-PLATFORM-visible');
  await expect(table).not.toContainText('AUDITUI-A-visible');
  await expect(table).not.toContainText('AUDITUI-B-visible');
  await expect(table).not.toContainText('AUDITUI-UNKNOWN-hidden');
  await expect(page.locator('.audit-count')).toHaveText('已授权范围内共 1 条');
  await exportScope(page, 'global', 'AUDITUI-PLATFORM-sensitive', ['AUDITUI-A-sensitive', 'AUDITUI-B-sensitive', 'AUDITUI-UNKNOWN-sensitive'], info.outputPath('global.xlsx'));
  await page.setViewportSize({ width: 390, height: 844 });
  await shot(page, 'global-audit-mobile');
  await page.setViewportSize({ width: 1440, height: 1000 });
  await shot(page, 'global-audit-desktop');
});

test('应用只读：仅应用菜单与查看动作，无导出清空及全局入口', async ({ page }) => {
  await login(page, 'APP');
  await selectApplication(page, 'A');
  expect(await renderedMenuLeaves(page)).not.toContain('全局审计');
  await auditPage(page, 'application');
  await filter(page, 'application');
  await expect(page.locator('.audit-page .p-datatable-tbody')).toContainText('AUDITUI-A-visible');
  await expect(page.getByRole('button', { name: '导出', exact: true })).toHaveCount(0);
  await expect(page.getByRole('button', { name: '清空', exact: true })).toHaveCount(0);
  await shot(page, 'application-read-only');
  await page.goto('/#/audit/global');
  await expect(page.locator('.audit-page .p-datatable-tbody')).toHaveCount(0);
  await expect(page.locator('body')).not.toContainText('AUDITUI-PLATFORM-sensitive');
  await page.goto('/#/audit/logOperation');
  await expect(page.locator('body')).not.toContainText('AUDITUI-A-sensitive');
  await shot(page, 'old-audit-link-denied');
});

test('仅全局：无应用授权仍可从真实菜单读取平台日志', async ({ page }) => {
  await login(page, 'GLOBAL');
  expect(await renderedMenuLeaves(page)).not.toContain('应用审计');
  await auditPage(page, 'global');
  const response = await filter(page, 'global');
  expect(response.request().headers()['x-application-id']).toBeUndefined();
  await expect(page.locator('.audit-page .p-datatable-tbody')).toContainText('AUDITUI-PLATFORM-visible');
  await expect(page.locator('.audit-page')).not.toContainText('AUDITUI-A-visible');
  await shot(page, 'global-only-no-application');
});

test('均无查看权限：隐藏空审计父菜单，历史链接无数据', async ({ page }) => {
  await login(page, 'NONE');
  await expect(page.locator('.p-panelmenu-header').filter({ hasText: '审计' })).toHaveCount(0);
  const menus = await renderedMenuLeaves(page);
  expect(menus).not.toContain('应用审计');
  expect(menus).not.toContain('全局审计');
  await page.goto('/#/audit/application');
  await expect(page.locator('.audit-page .p-datatable-tbody')).toHaveCount(0);
  await expect(page.locator('body')).not.toContainText('AUDITUI-A-visible');
  await shot(page, 'no-audit-permissions');
});

test('缺业务来源权限：列表计数详情与导出均不泄漏业务日志', async ({ page }, info) => {
  await login(page, 'RESTRICTED');
  await selectApplication(page, 'A');
  await auditPage(page, 'application');
  await filter(page, 'application');
  await expect(page.locator('.audit-count')).toHaveText('已授权范围内共 0 条');
  await expect(page.locator('.audit-page')).not.toContainText('AUDITUI-A-visible');
  await expect(page.locator('.audit-page').getByRole('button', { name: '日志详情', exact: true })).toHaveCount(0);
  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: '导出', exact: true }).click();
  const file = await download;
  const path = info.outputPath('source-restricted.xlsx');
  await file.saveAs(path);
  const book = XLSX.readFile(path);
  expect(book.SheetNames.map(name => XLSX.utils.sheet_to_csv(book.Sheets[name])).join('\n')).not.toContain('AUDITUI-A-sensitive');
  await shot(page, 'source-module-denied');
});

test('应用审计：A 的真实响应延迟至 B 查询后返回，不覆盖 B', async ({ page }) => {
  await login(page, 'BOTH');
  await selectApplication(page, 'A');
  await auditPage(page, 'application');
  await filter(page, 'application');
  const bLoaded = page.waitForResponse(response => response.url().includes('/api/logOperation/page')
    && response.request().headers()['x-application-id'] === required('B')
    && response.request().postDataJSON().searchKey === 'AUDITUI-');
  await page.route('**/api/logOperation/page', async route => {
    if (route.request().headers()['x-application-id'] !== required('A')) { await route.continue(); return; }
    const response = await route.fetch();
    expect(response.status()).toBe(200);
    await bLoaded;
    await route.fulfill({ response });
  });
  const requested = page.waitForRequest(request => request.url().includes('/api/logOperation/page') && request.headers()['x-application-id'] === required('A'));
  await page.getByRole('button', { name: '查询', exact: true }).click();
  await requested;
  await selectApplication(page, 'B');
  await auditPage(page, 'application');
  await filter(page, 'application');
  await page.unrouteAll({ behavior: 'wait' });
  await expect(page.locator('.audit-page .p-datatable-tbody')).toContainText('AUDITUI-B-visible');
  await expect(page.locator('.audit-page .p-datatable-tbody')).not.toContainText('AUDITUI-A-visible');
  await shot(page, 'delayed-a-cannot-overwrite-b');
});

test('撤权：第二会话真实成员菜单撤销 A，既有审计会话拒绝后清态且 B 保留', async ({ page, browser }) => {
  await login(page, 'APP');
  await selectApplication(page, 'A');
  await auditPage(page, 'application');
  await filter(page, 'application');
  const ownerContext = await browser.newContext({ baseURL: process.env.E2E_APP_URL, locale: 'zh-CN', storageState: { cookies: [], origins: [] } });
  try {
    const owner = await ownerContext.newPage();
    await login(owner, 'OWNER');
    await selectApplication(owner, 'A');
    await navigateByMenu(owner, '应用成员', '系统');
    await owner.getByLabel('后台账号', { exact: true }).fill(required('APP_ACCOUNT'));
    const loaded = owner.waitForResponse(value => value.url().includes('/api/applicationMember/page') && value.request().method() === 'POST');
    await owner.getByRole('button', { name: '查询', exact: true }).click();
    expect((await loaded).status()).toBe(200);
    await owner.getByRole('row').filter({ hasText: required('APP_ACCOUNT') }).getByRole('button', { name: '撤销成员授权', exact: true }).click();
    const revoked = owner.waitForResponse(value => value.url().includes('/api/applicationMember/revoke') && value.request().method() === 'POST');
    await owner.locator('.p-confirmdialog:visible').getByRole('button', { name: /确定|确认/ }).click();
    expect((await revoked).status()).toBe(200);
    await shot(owner, 'audit-membership-revoked-through-menu');
    const denied = page.waitForResponse(value => value.url().includes('/api/logOperation/page') && value.request().method() === 'POST');
    await page.getByRole('button', { name: '查询', exact: true }).click();
    expect((await denied).status()).toBe(404);
    await expect(page.locator('.audit-page .p-datatable-tbody')).toHaveCount(0);
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(page.locator('body')).not.toContainText('AUDITUI-A-sensitive');
    await shot(page, 'revoked-audit-cleared');
    await selectApplication(page, 'B');
    await auditPage(page, 'application');
    await filter(page, 'application');
    await expect(page.locator('.audit-page .p-datatable-tbody')).toContainText('AUDITUI-B-visible');
    await shot(page, 'audit-b-unaffected-by-a-revocation');
  } finally { await ownerContext.close(); }
});
