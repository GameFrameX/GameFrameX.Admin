import { readField } from './admin-stack';
import { expect, test } from '@playwright/test';
import { expectApiSuccess, waitForApiResponse } from './api-response';
import { expectOverview, navigateByMenu, shot } from './helpers';

test('玩家订单与履约账本通过各自的列表接口展示玩家归属', async ({ page }) => {
  await page.goto('/');
  await expectOverview(page);
  for (const [title, moduleName] of [['玩家订单', 'GamePlayerOrder'], ['玩家订单履约', 'GamePlayerOrderFulfillment']]) {
    const pending = waitForApiResponse(page, moduleName + '/Page');
    if (moduleName === 'GamePlayerOrder') {
      await navigateByMenu(page, title, '商业化');
    } else {
      await page.locator('.gamePlayerOrder-container').getByRole('link', { name: title }).click();
    }
    const envelope = await expectApiSuccess(await pending);
    const table = page.locator('.' + moduleName + '-container .p-datatable').last();
    await expect(table).toBeVisible();
    const requestedPlayer = process.env.E2E_ORDER_PLAYER_ID;
    const items = readField(envelope.data, 'items');
    expect(Array.isArray(items)).toBe(true);
    const players = (items as unknown[]).map(row => String(readField(row, 'playerId')));
    const playerId = requestedPlayer || players[0];
    if (playerId) {
      expect(players).toContain(String(playerId));
      const cell = table.locator('tbody td').filter({ hasText: String(playerId) }).first();
      await cell.scrollIntoViewIfNeeded();
      await expect(cell).toBeVisible();
      await expect(cell).toHaveCSS('text-align', 'right');
    }
    await shot(page, moduleName);
    await page.getByRole('button', { name: '深色模式' }).click();
    await expect(page.locator('html')).toHaveClass(/\bdark\b/);
    await shot(page, moduleName + '-dark');
    await page.getByRole('button', { name: '深色模式' }).click();
    await expect(page.locator('html')).not.toHaveClass(/\bdark\b/);
  }
});
