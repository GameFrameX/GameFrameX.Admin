import { waitForApiResponse } from './api-response';
import { expect, test, type Locator, type Page } from '@playwright/test';
import { readField } from './admin-stack';
import { navigateByMenu, shot } from './helpers';

const dialogFor = (page: Page) => page.locator('.base-edit-dialog:visible');

async function openList(page: Page, menu: string, group: string, endpoint: string) {
  const loaded = waitForApiResponse(page, `${endpoint}/page`);
  await navigateByMenu(page, menu, group);
  const response = await loaded;
  expect(response.ok()).toBe(true);
  expect(readField(await response.json(), 'code')).toBe(0);
}

async function expectDialogFits(dialog: Locator, expectedColumns: number) {
  await expect(dialog).toBeVisible();
  await expect.poll(() => dialog.evaluate((root) => {
    const grid = root.querySelector<HTMLElement>('.base-edit-dialog-grid')!;
    const content = root.querySelector<HTMLElement>('.p-dialog-content')!;
    const { left, right } = grid.getBoundingClientRect();
    const bounds = root.getBoundingClientRect();
    const controls = Array.from(grid.querySelectorAll('input, textarea, [role="combobox"]'))
      .filter(control => control.getBoundingClientRect().width > 1);
    const clippedLabels = Array.from(grid.querySelectorAll('label')).filter(label => {
      if (label.getBoundingClientRect().width === 0) return false;
      const range = document.createRange();
      range.selectNodeContents(label);
      const text = range.getBoundingClientRect();
      const cell = label.getBoundingClientRect();
      return text.left < cell.left - 1 || text.right > cell.right + 1;
    });
    return {
      columns: getComputedStyle(grid).gridTemplateColumns.split(' ').length,
      insideViewport: bounds.left >= 0 && bounds.right <= window.innerWidth,
      horizontalOverflow: content.scrollWidth > content.clientWidth + 1,
      clippedLabels: clippedLabels.map(label => label.textContent?.trim()),
      clippedControls: controls.filter(control => {
        const rect = control.getBoundingClientRect();
        return rect.left < left - 1 || rect.right > right + 1;
      }).map(control => control.getAttribute('name') ?? control.className),
    };
  })).toEqual({
    columns: expectedColumns,
    insideViewport: true,
    horizontalOverflow: false,
    clippedLabels: [],
    clippedControls: [],
  });
}

test('桌面新增区服时长标签换行，长内容可以完整编辑', async ({ page }) => {
  await page.goto('/');
  await openList(page, '游戏区服', '区服', 'gameArea');
  await page.getByRole('button', { name: '新增', exact: true }).click();
  const dialog = dialogFor(page);
  const url = dialog.locator('input[name="httpManageUrl"]');
  const address = `https://example.invalid/${'long-segment-'.repeat(16)}end`;
  await url.fill(address);
  await url.press('End');
  await expect(url).toHaveValue(address);
  await expectDialogFits(dialog, 2);
  const help = dialog.getByRole('button', { name: 'Http 管理连接地址的说明', exact: true });
  const helpId = await help.getAttribute('aria-controls');
  expect(helpId).toBeTruthy();
  const instructions = dialog.locator(`[id="${helpId}"]`);
  await expect(help).toHaveAttribute('aria-expanded', 'false');
  await expect(instructions).toBeHidden();
  await help.click();
  await expect(help).toHaveAttribute('aria-expanded', 'true');
  await expect(instructions).toContainText('https://admin.example.com:8080');
  await expect(instructions).toContainText('最多 255 个字符');
  await expect(instructions).toBeVisible();
  expect((await instructions.boundingBox())!.y).toBeGreaterThan((await url.boundingBox())!.y);
  await expect(url).toHaveValue(address);
  await expectDialogFits(dialog, 2);
  await shot(page, 'desktop-add-long-value');
  await help.press('Space');
  await expect(help).toHaveAttribute('aria-expanded', 'false');
  await expect(instructions).toBeHidden();

  const access = dialog.locator('textarea[name="accessControls"]');
  const value = '长期访问策略'.repeat(70);
  await access.fill(value);
  await expect(access).toHaveValue(value);
  await expect(dialog.locator('.p-dialog-content')).toHaveJSProperty('scrollLeft', 0);
  await expectDialogFits(dialog, 2);
  await shot(page, 'desktop-add-long-label-and-multiline-value');
  await dialog.getByRole('button', { name: '取消', exact: true }).click();
});

test('390 像素视口编辑区服时标签在输入框上方，弹框两侧完整', async ({ page }) => {
  await page.goto('/');
  await openList(page, '游戏区服', '区服', 'gameArea');
  await page.setViewportSize({ width: 390, height: 750 });
  await page.getByRole('button', { name: '编辑', exact: true }).first().click();
  const dialog = dialogFor(page);
  await expect(dialog.locator('input[name="name"]')).toHaveValue(/\S/);
  const endpoint = dialog.locator('input[name="webSocketUrl"]');
  const longValue = `ws://example.invalid/${'subsystem-'.repeat(20)}end`;
  await endpoint.fill(longValue);
  await endpoint.press('End');
  await expect(endpoint).toHaveValue(longValue);
  const help = dialog.getByRole('button', { name: 'WebSocket连接地址的说明', exact: true });
  await help.click();
  await expect(dialog.locator(`[id="${await help.getAttribute('aria-controls')}"]`)).toContainText('wss://game.example.com/ws');
  await expectDialogFits(dialog, 1);
  await shot(page, 'narrow-edit-long-value');
  await dialog.getByRole('button', { name: '取消', exact: true }).click();
  await expect(dialog).toHaveCount(0);
});

test('分组表单随弹框一起切换为单列，密码、数字和日期控件留在可见区域', async ({ page }) => {
  await page.goto('/');
  await openList(page, 'Client API 策略', 'C 端交付', 'clientApiPolicy');
  await page.getByRole('button', { name: '新增', exact: true }).click();
  const dialog = dialogFor(page);
  await expect(dialog.locator('input[name="signingKey"]')).toBeVisible();
  await expectDialogFits(dialog, 2);
  await dialog.getByRole('button', { name: '取消', exact: true }).click();

  await page.setViewportSize({ width: 390, height: 750 });
  await page.getByRole('button', { name: '新增', exact: true }).click();
  await expectDialogFits(dialog, 1);
  const group = dialog.locator('.base-edit-field-group__grid').filter({ has: page.locator('input[name="signingKey"]') });
  await expect.poll(() => group.evaluate((element) => getComputedStyle(element).gridTemplateColumns.split(' ').length)).toBe(1);
  await shot(page, 'narrow-grouped-form');
});

test('新增奖励模板的明细字段在窄屏可以独立展开说明', async ({ page }) => {
  await page.goto('/');
  await openList(page, '奖励模板', '内容运营', 'gameRewardTemplate');
  await page.setViewportSize({ width: 390, height: 750 });
  await page.getByRole('button', { name: '新增', exact: true }).click();
  const dialog = dialogFor(page);
  await dialog.getByRole('button', { name: '添加奖励道具', exact: true }).click();
  const catalogueHelp = dialog.getByRole('button', { name: '选择目录的说明', exact: true });
  const itemHelp = dialog.getByRole('button', { name: '请选择奖励道具的说明', exact: true });
  await catalogueHelp.click();
  await expect(catalogueHelp).toHaveAttribute('aria-expanded', 'true');
  await expect(itemHelp).toHaveAttribute('aria-expanded', 'false');
  await expectDialogFits(dialog, 1);
  await shot(page, 'narrow-reward-field-help');
});

test('移动抽屉的开关不会改变桌面侧边栏的展开状态', async ({ page }) => {
  await page.goto('/');
  await openList(page, '游戏区服', '区服', 'gameArea');
  const sidebar = page.locator('.aside-panel');
  const menuButton = page.locator('.layout-header .collapse-btn');
  const drawer = page.locator('.mobile-menu-drawer');
  await expect(sidebar).toBeVisible();
  await expect(sidebar).not.toHaveClass(/aside-panel-collapsed/);

  await page.setViewportSize({ width: 840, height: 760 });
  await expect(sidebar).toHaveCount(0);
  await expect(menuButton).toHaveAttribute('aria-expanded', 'false');
  await menuButton.click();
  await expect(drawer.getByRole('link', { name: '游戏区服', exact: true })).toBeVisible();
  await expect(menuButton).toHaveAttribute('aria-expanded', 'true');
  await page.setViewportSize({ width: 1280, height: 760 });
  await expect(drawer).toHaveCount(0);
  await expect(sidebar.getByRole('link', { name: '游戏区服', exact: true })).toBeVisible();
  await expect(sidebar).not.toHaveClass(/aside-panel-collapsed/);
  await shot(page, 'desktop-sidebar-after-mobile-drawer');

  await menuButton.click();
  await expect(sidebar).toHaveClass(/aside-panel-collapsed/);
  await page.setViewportSize({ width: 840, height: 760 });
  await expect(drawer).toHaveCount(0);
  await page.setViewportSize({ width: 1280, height: 760 });
  await expect(sidebar).toHaveClass(/aside-panel-collapsed/);
  await menuButton.click();
  await expect(sidebar).not.toHaveClass(/aside-panel-collapsed/);
});
