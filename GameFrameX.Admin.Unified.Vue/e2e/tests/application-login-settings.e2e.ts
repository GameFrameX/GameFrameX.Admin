import { readField } from './admin-stack';
import { expect, test } from '@playwright/test';
import { navigateByMenu, selectTestApplication, shot } from './helpers';
import { expectApiSuccess, waitForApiResponse } from './api-response';

test('独立登录配置按渠道新增、停用、回显和删除，微信凭据不依赖支付配置', async ({ page }) => {
  const token = 'login' + Date.now();
  const dialog = page.getByRole('dialog');
  const confirmation = page.getByRole('alertdialog');
  const save = dialog.getByRole('button', { name: '保存', exact: true });
  const row = page.getByRole('row').filter({ hasText: token });
  const settings = page.getByRole('button', { name: '应用登录方式' });
  const submit = async (action: string, confirm = false) => {
    const pending = waitForApiResponse(page, 'GameLoginConfiguration/' + action);
    const refresh = waitForApiResponse(page, 'GameLoginConfiguration/List');
    if (action !== 'Delete') await save.click();
    if (confirm) await confirmation.getByRole('button', { name: '确定' }).click();
    expect((await (await pending).json()).code).toBe(0);
    const result = await (await refresh).json();
    expect(result.code).toBe(0);
    expect(JSON.stringify(result)).not.toContain('fixture-secret');
    await expect(dialog).toHaveCount(0);
  };

  await page.goto('/');
  await navigateByMenu(page, '应用管理', '系统');
  await expect(page.getByRole('button', { name: '登录方式', exact: true })).toHaveCount(0);
  await selectTestApplication(page);
  await navigateByMenu(page, '分包管理', 'C 端交付');
  const areaResponse = waitForApiResponse(page, 'GameArea/SelectString');
  await page.getByRole('button', { name: '新增', exact: true }).click();
  const areas: { Id: string; Value: string }[] = (await expectApiSuccess(await areaResponse)).data;
  const loginArea = dialog.getByRole('combobox', { name: '登录区服' });
  await loginArea.click();
  if (areas.length) {
    await expect(page.getByRole('option')).toHaveText(areas.map(area => area.Value));
    await shot(page, 'package-login-area-options');
    await page.getByRole('option').first().click();
  } else {
    await expect(page.getByText('暂无可用区服', { exact: true }).last()).toBeVisible();
    await page.keyboard.press('Escape');
  }
  await expect(dialog.getByPlaceholder('登录渠道')).toHaveCount(0);
  await dialog.getByPlaceholder('包名', { exact: true }).fill(token);
  await dialog.getByPlaceholder('分包名称', { exact: true }).fill(token);
  await dialog.getByPlaceholder('分包版本号', { exact: true }).fill('1.0.0');
  const added = waitForApiResponse(page, 'GameAppPackage/Add');
  await dialog.getByRole('button', { name: '确定' }).click();
  const response = await added;
  await expectApiSuccess(response);
  expect(String(readField(response.request().postDataJSON(), 'loginAreaId'))).toBe(String(areas[0]?.Id ?? 0));
  await expect(dialog).toHaveCount(0);

  await row.getByText('编辑', { exact: true }).click();
  await expect(loginArea).toHaveText(areas[0]?.Value ?? '选择区服');
  await shot(page, 'package-login-area-selected');
  await dialog.getByRole('button', { name: '取消' }).click();

  const listed = waitForApiResponse(page, 'GameLoginConfiguration/List');
  await navigateByMenu(page, '登录配置', 'C 端交付');
  expect((await (await listed).json()).code).toBe(0);
  await settings.click();
  const newlyEnabled: string[] = [];
  for (const name of ['微信小游戏登录', '设备登录']) {
    const checkbox = dialog.getByRole('checkbox', { name });
    if (!await checkbox.isChecked()) {
      newlyEnabled.push(name);
      await checkbox.check();
    }
  }
  await submit('UpdatePolicy');
  await page.getByRole('button', { name: '新增', exact: true }).click();
  await save.click();
  await expect(dialog.getByText(/请检查分包/)).toBeVisible();
  await dialog.locator('.p-select').first().click();
  await page.getByRole('option', { name: token, exact: true }).click();
  await dialog.locator('#channel').fill('wechatminigame');
  await dialog.locator('.p-select').nth(1).click();
  await page.getByRole('option', { name: '设备登录' }).click();
  await expect(dialog.locator('#appId')).toHaveCount(0);
  await dialog.locator('.p-select').nth(1).click();
  await page.getByRole('option', { name: '微信小游戏登录' }).click();
  await expect(dialog.locator('.form-label-required')).toHaveCount(5);
  await dialog.locator('#appId').fill('wxfixture');
  await expect(page.locator('.p-select-overlay')).toHaveCount(0);
  await expect(dialog.getByText(/请检查分包/)).toHaveCount(0);
  await shot(page, 'independent-login-fields');
  await dialog.locator('#appSecret').fill('fixture-secret');
  await submit('Add');
  await expect(row).toContainText('已启用');
  await page.getByRole('button', { name: '深色模式' }).click();
  await expect(page.locator('html')).toHaveClass(/dark/);
  await row.getByText('编辑').click();
  await expect(dialog.locator('#appId')).toHaveValue('wxfixture');
  await expect(dialog.locator('#appSecret')).toHaveValue('');
  await page.setViewportSize({ width: 390, height: 844 });
  expect(await dialog.evaluate(element => element.scrollWidth <= element.clientWidth + 1)).toBe(true);
  await expect(dialog).toHaveCSS('opacity', '1');
  await shot(page, 'login-mobile-dark');
  await page.setViewportSize({ width: 1280, height: 800 });
  await dialog.getByRole('switch').click();
  await submit('Update', true);
  await page.reload();
  await expect(row).toContainText('已停用');
  await shot(page, 'disabled-login');
  await row.getByText('删除').click();
  await submit('Delete', true);
  await expect(row).toHaveCount(0);
  if (newlyEnabled.length) {
    await settings.click();
    for (const name of newlyEnabled) await dialog.getByRole('checkbox', { name }).uncheck();
    await submit('UpdatePolicy', true);
  }
  await navigateByMenu(page, '分包管理', 'C 端交付');
  await row.getByText('删除').click();
  const deleted = waitForApiResponse(page, 'GameAppPackage/Delete');
  await page.getByRole('button', { name: '确定', exact: true }).first().click();
  expect((await (await deleted).json()).code).toBe(0);
});
