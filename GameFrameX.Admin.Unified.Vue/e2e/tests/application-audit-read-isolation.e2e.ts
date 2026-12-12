import { test, expect } from '@playwright/test';
import { navigateByMenu, shot } from './helpers';

test.use({ storageState: { cookies: [], origins: [] } });

test('显式应用成员审计：真实菜单分页、搜索和下载均只展示当前应用', async ({ page }, testInfo) => {
  const applicationId = process.env.E2E_AUDIT_APPLICATION_ID;
  test.skip(!applicationId, '需要独占隔离数据库中的应用审计数据集');
  expect(applicationId).toMatch(/^[1-9]\d*$/);
  // 并发 Vite 实例会重写共享 public/config；仅固定本浏览器的运行地址，业务响应全部取真实隔离 API。
  await page.route('**/config/config.js', async route => {
    const response = await route.fetch();
    const body = `${await response.text()}\nwindow.__env__.VITE_API_URL = ${JSON.stringify(process.env.E2E_ADMIN_API_URL)};`;
    await route.fulfill({ response, body });
  });
  await page.goto('/#/login');
  await page.locator('#login-account').fill(process.env.E2E_ACCOUNT!);
  await page.locator('#login-password').fill(process.env.E2E_PASSWORD!);
  const login = page.waitForResponse(response => response.url().includes('/api/systemAuth/login') && response.request().method() === 'POST');
  await page.locator('.login-submit').click();
  expect((await login).status()).toBe(200);
  await page.getByRole('combobox', { name: '选择应用', exact: true }).click();
  await page.getByRole('option', { name: 'Audit Read A', exact: true }).click();
  const response = page.waitForResponse(value => value.url().includes('/api/logOperation/page') && value.request().method() === 'POST');
  await navigateByMenu(page, '应用审计', '审计');
  const result = await response;
  expect(result.status()).toBe(200);
  expect(result.request().headers()['x-application-id']).toBe(applicationId);
  const table = page.locator('.p-datatable-tbody');
  await expect(table).toContainText('C412-A-visible');
  await expect(table).not.toContainText('C412-B-hidden');
  await expect(table).not.toContainText('C412-Unknown-hidden');
  await shot(page, 'application-audit-only-a');
  const search = page.locator('input[placeholder*="关键字"], input[placeholder*="关键词"]').first();
  await search.fill('C412-B-hidden');
  const searched = page.waitForResponse(value => value.url().includes('/api/logOperation/page') && value.request().method() === 'POST');
  await search.press('Enter');
  expect((await searched).status()).toBe(200);
  await expect(table).not.toContainText('C412-A-visible');
  await expect(table).not.toContainText('C412-B-hidden');
  await shot(page, 'application-audit-hidden-search-empty');
  const reset = page.waitForResponse(value => value.url().includes('/api/logOperation/page') && value.request().method() === 'POST');
  await page.getByRole('button', { name: '重置', exact: true }).click();
  expect((await reset).status()).toBe(200);
  await expect(table).toContainText('C412-A-visible');
  const exported = page.waitForResponse(value => value.url().includes('/api/logOperation/export'));
  const downloaded = page.waitForEvent('download');
  await page.getByRole('button', { name: /导出/ }).click();
  expect((await exported).status()).toBe(200);
  const workbook = await downloaded;
  expect(await workbook.failure()).toBeNull();
  await workbook.saveAs(testInfo.outputPath('application-audit-a.xlsx'));
  await shot(page, 'application-audit-exported');
});
