import { expect, test } from '@playwright/test';
import { navigateByMenu, shot } from './helpers';
import { waitForApiResponse } from './api-response';

test('应用登录方式保存后在分包授权并回显', async ({ page }) => {
  await page.goto('/');
  await navigateByMenu(page, '应用管理', '系统');
  const settings = page.getByRole('button', { name: '登录方式', exact: true });
  await settings.click();
  const dialog = page.getByRole('dialog');
  const newlyEnabled: string[] = [];
  for (const name of ['微信小游戏登录', '会话续登']) {
    const checkbox = dialog.getByRole('checkbox', { name });
    if (!await checkbox.isChecked()) {
      newlyEnabled.push(name);
      await checkbox.check();
    }
  }
  const pending = waitForApiResponse(page, 'Application/UpdateLoginSettings');
  await dialog.getByRole('button', { name: '保存' }).click();
  expect((await (await pending).json()).code).toBe(0);
  await expect(dialog).toHaveCount(0);
  await page.reload();
  await expect(settings).toBeVisible();
  await settings.click();
  await expect(dialog.getByRole('checkbox', { name: '微信小游戏登录' })).toBeChecked();
  await shot(page, 'application-login-settings');
  await dialog.getByRole('button', { name: '取消' }).click();
  await page.getByRole('button', { name: '深色模式' }).click();
  await expect(page.locator('html')).toHaveClass(/dark/);
  await navigateByMenu(page, '分包管理', 'C 端交付');
  await page.getByRole('button', { name: '新增', exact: true }).click();
  const token = 'login' + Date.now();
  await dialog.getByPlaceholder('包名', { exact: true }).fill(token);
  await dialog.getByPlaceholder('分包名称', { exact: true }).fill(token);
  await dialog.getByPlaceholder('分包版本号', { exact: true }).fill('1.0.0');
  await dialog.getByPlaceholder('登录渠道').fill('wechatminigame');
  await dialog.getByRole('checkbox', { name: '微信小游戏登录' }).check();
  await dialog.getByRole('checkbox', { name: '会话续登' }).check();
  const added = waitForApiResponse(page, 'GameAppPackage/Add');
  await dialog.getByRole('button', { name: '确定' }).click();
  const response = await added;
  expect(response.request().postDataJSON().loginGrants).toContain('wechatminigame:wechatminigame');
  expect((await response.json()).code).toBe(0);
  await page.getByRole('row').filter({ hasText: token }).getByText('编辑').click();
  await expect(dialog.getByRole('checkbox', { name: '微信小游戏登录' })).toBeChecked();
  await expect(dialog.getByRole('checkbox', { name: '会话续登' })).toBeChecked();
  await page.setViewportSize({width: 390, height: 844});
  await expect(dialog).toBeVisible();
  expect(await dialog.evaluate(element => element.scrollWidth <= element.clientWidth + 1)).toBe(true);
  await dialog.getByRole('checkbox', { name: '微信小游戏登录' }).evaluate(element => element.scrollIntoView({ block: 'center' }));
  await expect(dialog.getByRole('checkbox', { name: '微信小游戏登录' })).toBeInViewport();
  await shot(page, 'package-login-grants');
  await page.setViewportSize({width: 1280, height: 800});
  await dialog.getByRole('checkbox', { name: '会话续登' }).uncheck();
  const updated = waitForApiResponse(page, 'GameAppPackage/Update');
  await dialog.getByRole('button', { name: '确定' }).click();
  expect((await (await updated).json()).code).toBe(0);
  await expect(dialog).toHaveCount(0);
  await page.getByRole('row').filter({ hasText: token }).getByText('编辑').click();
  await expect(dialog.getByRole('checkbox', { name: '会话续登' })).not.toBeChecked();
  await expect(dialog.getByRole('checkbox', { name: '微信小游戏登录' })).toBeChecked();
  await page.keyboard.press('Escape');
  await page.getByRole('row').filter({ hasText: token }).getByText('删除').click();
  const deleted = waitForApiResponse(page, 'GameAppPackage/Delete');
  await page.getByRole('button', { name: '确定', exact: true }).first().click();
  expect((await (await deleted).json()).code).toBe(0);
  await expect(page.getByRole('row').filter({ hasText: token })).toHaveCount(0);
  await navigateByMenu(page, '应用管理', '系统');
  await settings.click();
  for (const name of newlyEnabled.length ? newlyEnabled : ['会话续登']) {
    await dialog.getByRole('checkbox', { name }).uncheck();
  }
  await dialog.getByRole('button', {name: '保存'}).click();
  const confirmation = page.getByRole('alertdialog');
  await expect(confirmation).toContainText('所有分包');
  const restored = waitForApiResponse(page, 'Application/UpdateLoginSettings');
  await confirmation.getByRole('button', {name: '确定'}).click();
  expect((await (await restored).json()).code).toBe(0);
  await expect(dialog).toHaveCount(0);
  await page.reload();
  await settings.click();
  for (const name of newlyEnabled.length ? newlyEnabled : ['会话续登']) {
    await expect(dialog.getByRole('checkbox', {name})).not.toBeChecked();
  }
  if (!newlyEnabled.length) {
    await dialog.getByRole('checkbox', {name: '会话续登'}).check();
    const reset = waitForApiResponse(page, 'Application/UpdateLoginSettings');
    await dialog.getByRole('button', {name: '保存'}).click();
    expect((await (await reset).json()).code).toBe(0);
  }
});
