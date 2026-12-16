import { expect, test } from '@playwright/test';
import { navigateByMenu, shot, superadminPage } from './helpers';

test('菜单管理显示业务权限，旧自动权限在树和搜索中均已移除', async ({ browser }) => {
  const page = await superadminPage(browser);
  try {
    await page.goto('/');
    const menuResponse = () => page.waitForResponse(response =>
      new URL(response.url()).pathname.toLowerCase() === '/api/globalmenu/list' && response.request().method() === 'GET');
    const tree = menuResponse();
    await navigateByMenu(page, '菜单管理', '系统');
    const payload = await (await tree).json();
    expect(payload.code).toBe(0);
    expect(JSON.stringify(payload.data)).not.toContain('permission:auto:');

    const menu = page.locator('.sys-menu-container');
    const table = menu.locator('.menu-tree-table');
    await expect(table.getByText('gameRole:page', { exact: true })).toBeVisible();
    await expect(table.getByText('gameAreaClassify:select', { exact: true })).toBeVisible();
    await expect(table.getByText('查看调度集群', { exact: true })).toBeVisible();
    await expect(table.getByText(/^自动权限:/)).toHaveCount(0);
    await shot(page, 'business-menu-permissions');

    await menu.locator('input.p-inputtext').first().fill('自动权限:');
    const search = menuResponse();
    await menu.getByRole('button', { name: /搜索|查询/ }).first().click();
    const response = await search;
    expect(new URL(response.url()).searchParams.get('title')).toBe('自动权限:');
    expect((await response.json()).data).toEqual([]);
    await expect(table.locator('.crud-data-table-empty')).toBeVisible();
    await shot(page, 'retired-automatic-permission-search');
  } finally {
    await page.context().close();
  }
});
