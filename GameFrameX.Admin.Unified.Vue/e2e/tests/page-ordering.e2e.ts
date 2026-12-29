import { test, expect } from '@playwright/test';
import { expectOverview, navigateApplicationAudit, navigateByMenu, shot, superadminPage } from './helpers';
import { readField } from './admin-stack';

// 分页排序统一实现（输出类型属性名白名单；默认创建时间降序、主键作次序键）。
// 本组是 UI 渲染证据：不带排序参数的页面按服务端默认顺序渲染，表格首行即响应首条；排序属性与方向由请求体决定。
// 种子数据的创建时间序与主键序一致，默认字段的回归证据在后端 PostgreSQL 用例（SystemConfigPageOrderingTests / LogPagePostgresTests）。
// 真实页面没有可排序列头，排序请求经路由重写在页面会话内发出，复用页面自带的鉴权与应用范围头。
// 分页响应是 PascalCase 线格式，统一经 readField 读取。
const isDefaultOrdered = (rows: unknown[]): boolean =>
  rows.every((row, index) => {
    if (index === 0) return true;
    const previousTime = Number(readField(rows[index - 1], 'createdTime'));
    const previousId = BigInt(String(readField(rows[index - 1], 'id')));
    const currentTime = Number(readField(row, 'createdTime'));
    const currentId = BigInt(String(readField(row, 'id')));
    return previousTime > currentTime || (previousTime === currentTime && previousId > currentId);
  });
const threadIds = (rows: unknown[]): number[] =>
  rows.map(row => {
    const value = readField(row, 'threadId');
    // PostgreSQL 升序把 NULL 排在最后、降序排在最前，映射为最大值后两种方向都与数值排序一致。
    return typeof value === 'number' ? value : Number.MAX_SAFE_INTEGER;
  });
// 首次进入路由时 Vite 按需编译页面，分页响应可能晚于默认 15s
const PAGE_RESPONSE_TIMEOUT = 60_000;
const OPERATION_PAGE_URL = '**/api/logOperation/page';
const operationPage = (value: { url: () => string; request: () => { method(): string } }) =>
  value.url().includes('/api/logOperation/page') && value.request().method() === 'POST';

test.describe('分页排序统一实现', () => {
  test('应用审计操作日志按服务端默认顺序渲染：创建时间降序，同时间按主键降序', async ({ page }) => {
    await page.goto('/');
    await expectOverview(page);
    const pending = page.waitForResponse(operationPage, { timeout: PAGE_RESPONSE_TIMEOUT });
    await navigateApplicationAudit(page, '操作日志');
    const response = await pending;
    expect(response.ok()).toBe(true);
    const request = response.request().postDataJSON() as Record<string, unknown>;
    expect(request.orderBy ?? '').toBe('');
    const envelope = await response.json();
    expect(envelope.code).toBe(0);
    const rows = readField(envelope.data, 'items') as unknown[];
    expect(rows.length).toBeGreaterThan(1);
    expect(isDefaultOrdered(rows)).toBe(true);
    const firstRow = page.locator('.p-datatable-tbody tr').first();
    await expect(firstRow).toContainText(String(readField(rows[0], 'displayTitle')), { timeout: 20_000 });
    await expect(firstRow).toContainText(String(readField(rows[0], 'account')));
    await shot(page, 'audit-operation-log-default-order');
  });

  test('操作日志分页按请求体的排序属性与方向返回，未知字段回退默认顺序', async ({ page }) => {
    await page.goto('/');
    await expectOverview(page);
    const rewriteSort = async (orderBy: string, isDescending: boolean) => {
      await page.unroute(OPERATION_PAGE_URL);
      await page.route(OPERATION_PAGE_URL, async route => {
        const body = route.request().postDataJSON() as Record<string, unknown>;
        await route.continue({ postData: JSON.stringify({ ...body, orderBy, isDescending }) });
      });
    };
    const firstRow = page.locator('.p-datatable-tbody tr').first();

    await rewriteSort('threadId', false);
    const ascendingPending = page.waitForResponse(operationPage, { timeout: PAGE_RESPONSE_TIMEOUT });
    await navigateApplicationAudit(page, '操作日志');
    const ascending = await ascendingPending;
    expect(ascending.request().postDataJSON()).toMatchObject({ orderBy: 'threadId', isDescending: false });
    const ascendingEnvelope = await ascending.json();
    expect(ascendingEnvelope.code).toBe(0);
    const ascendingRows = readField(ascendingEnvelope.data, 'items') as unknown[];
    expect(ascendingRows.length).toBeGreaterThan(1);
    expect(threadIds(ascendingRows)).toEqual([...threadIds(ascendingRows)].sort((a, b) => a - b));
    await expect(firstRow).toContainText(String(readField(ascendingRows[0], 'displayTitle')), { timeout: 20_000 });
    await shot(page, 'audit-operation-log-thread-id-ascending');

    await rewriteSort('threadId', true);
    const descendingPending = page.waitForResponse(operationPage, { timeout: PAGE_RESPONSE_TIMEOUT });
    await page.getByRole('button', { name: '查询', exact: true }).click();
    const descending = await descendingPending;
    expect(descending.request().postDataJSON()).toMatchObject({ orderBy: 'threadId', isDescending: true });
    const descendingEnvelope = await descending.json();
    expect(descendingEnvelope.code).toBe(0);
    const descendingRows = readField(descendingEnvelope.data, 'items') as unknown[];
    expect(threadIds(descendingRows)).toEqual([...threadIds(descendingRows)].sort((a, b) => b - a));
    await expect(firstRow).toContainText(String(readField(descendingRows[0], 'displayTitle')), { timeout: 20_000 });

    await rewriteSort('1; --', false);
    const fallbackPending = page.waitForResponse(operationPage, { timeout: PAGE_RESPONSE_TIMEOUT });
    await page.getByRole('button', { name: '查询', exact: true }).click();
    const fallback = await fallbackPending;
    expect(fallback.ok()).toBe(true);
    const fallbackEnvelope = await fallback.json();
    expect(fallbackEnvelope.code).toBe(0);
    const fallbackRows = readField(fallbackEnvelope.data, 'items') as unknown[];
    expect(fallbackRows.length).toBeGreaterThan(1);
    expect(isDefaultOrdered(fallbackRows)).toBe(true);
    await expect(firstRow).toContainText(String(readField(fallbackRows[0], 'displayTitle')), { timeout: 20_000 });
    await shot(page, 'audit-operation-log-unknown-orderby-fallback');
  });

  test('参数配置页按服务端默认顺序渲染：创建时间降序，同时间按主键降序', async ({ browser }) => {
    const page = await superadminPage(browser);
    await page.goto('/');
    await expectOverview(page);
    const pending = page.waitForResponse(
      value => value.url().includes('/api/systemConfig/page') && value.request().method() === 'POST',
      { timeout: PAGE_RESPONSE_TIMEOUT },
    );
    await navigateByMenu(page, '参数配置', '系统');
    const response = await pending;
    expect(response.ok()).toBe(true);
    // 页面请求不带排序参数时由服务端默认排序决定顺序
    const request = response.request().postDataJSON() as Record<string, unknown>;
    expect(request.orderBy ?? '').toBe('');
    const envelope = await response.json();
    expect(envelope.code).toBe(0);
    const rows = readField(envelope.data, 'items') as unknown[];
    expect(rows.length).toBeGreaterThan(1);
    expect(isDefaultOrdered(rows)).toBe(true);
    await expect(page.locator('.p-datatable-tbody tr').first()).toContainText(String(readField(rows[0], 'name')), { timeout: 20_000 });
    await shot(page, 'system-config-default-order');
    await page.context().close();
  });
});
