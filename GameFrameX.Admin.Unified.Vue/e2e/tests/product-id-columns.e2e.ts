import { test, expect, type Page, type Response } from '@playwright/test';
import { expectOverview, navigateByMenu, shot } from './helpers';

// 商品编号统一为 ProductId（C473）：用真实浏览器证明订单页与发货账本页的列头、高级筛选与请求 payload 已是 ProductId，不再有 Sku。
// 运行在 e2e 独占栈（joint-fixtures normal 阶段）；发货账本不是侧边栏叶子，经订单页的「权益发货账本」链接进入。
// 1920 宽桌面视口：订单页列多，默认 1280 视口下 ProductId 列被右侧冻结的操作列遮住一半，截图无法完整证明列头。
test.use({ viewport: { width: 1920, height: 1000 } });
const TARGETS = [
  { key: 'order', leaf: '游戏订单', header: /商品 ProductId/, pagePath: '/api/gameOrder/page' },
  { key: 'ledger', leaf: '权益发货账本', header: /^ProductId$/, pagePath: '/api/gameOrderFulfillment/page' },
] as const;

const KEYWORD = '941500501';

function readByKey(body: unknown, name: string): unknown {
  if (!body || typeof body !== 'object') return undefined;
  const record = body as Record<string, unknown>;
  const key = Object.keys(record).find(k => k.toLowerCase() === name.toLowerCase());
  return key === undefined ? undefined : record[key];
}

function isPageRequest(response: Response, pagePath: string): boolean {
  return new URL(response.url()).pathname.toLowerCase() === pagePath.toLowerCase() && response.request().method() === 'POST';
}

async function openTarget(page: Page, target: (typeof TARGETS)[number]): Promise<void> {
  await page.goto('/');
  await expectOverview(page);
  await navigateByMenu(page, '游戏订单', '商业化');
  if (target.key === 'ledger') {
    const pending = page.waitForResponse(response => isPageRequest(response, target.pagePath), { timeout: 15_000 });
    await page.getByRole('link', { name: '权益发货账本', exact: true }).click();
    expect((await (await pending).json()).code).toBe(0);
    await expect(page.locator('.gameOrderFulfillmentEntity-container')).toBeVisible();
  }
}

for (const target of TARGETS) {
  test(`${target.leaf}：列头与高级筛选为 ProductId，筛选值进入请求 payload`, async ({ page }) => {
    await openTarget(page, target);

    // 列头：恰有一个 ProductId 列，没有任何 SKU 列。
    const headers = page.locator('.p-datatable-thead th');
    await expect(headers.filter({ hasText: target.header })).toHaveCount(1);
    const productHeader = headers.filter({ hasText: target.header });
    await productHeader.scrollIntoViewIfNeeded();
    await shot(page, `${target.key}-productid-column-header`);
    // 高级筛选：展开后可见 ProductId 输入框，且没有任何 SKU 筛选。
    const advancedToggle = page.locator('role=button[name=/高级/]').first();
    if (await advancedToggle.isVisible().catch(() => false)) {
      await advancedToggle.click();
    }
    const filterInput = page.locator('.search-form input[placeholder="请输入 ProductId"]');
    await expect(filterInput).toBeVisible();
    await expect(page.locator('.search-form').getByText(/SKU/i)).toHaveCount(0);
    await shot(page, `${target.key}-productid-column-and-filter`);

    // 真实输入 + 查询：请求 payload 携带 ProductId 等值筛选，不含任何 sku 键。
    await filterInput.fill(KEYWORD);
    const pending = page.waitForResponse(response => isPageRequest(response, target.pagePath), { timeout: 15_000 });
    await page.locator('.search-form').getByRole('button', { name: /^(搜索|查询)$/ }).first().click();
    const response = await pending;
    expect(response.ok()).toBe(true);
    expect((await response.json()).code).toBe(0);
    const body = response.request().postDataJSON();
    expect(String(readByKey(body, 'ProductId'))).toBe(KEYWORD);
    expect(JSON.stringify(body).toLowerCase()).not.toContain('sku');
    await shot(page, `${target.key}-productid-filtered`);
  });
}
