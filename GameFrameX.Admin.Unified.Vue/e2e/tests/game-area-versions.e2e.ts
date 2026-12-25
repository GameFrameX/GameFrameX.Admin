import { expect, test } from '@playwright/test';
import { isolatedAdminOrigin, readField } from './admin-stack';
import { navigateByMenu, pickDateTime, selectTestApplication, shot } from './helpers';

test('游戏区服版本号可独立填写、留空或清空', async ({ page }) => {
  const origin = isolatedAdminOrigin();
  const classification = 'version-' + Date.now();
  await page.goto('/');
  await selectTestApplication(page);
  await navigateByMenu(page, '游区分类', '区服');
  const dialog = page.locator('.base-edit-dialog');
  const add = page.getByRole('button', { name: '新增', exact: true });
  const save = dialog.getByRole('button', { name: '确定', exact: true });
  const field = (name: string) => dialog.locator(`[name="${name}"]`);
  await add.click();
  await field('name').fill(classification);
  await field('description').fill(classification);
  await field('httpManagerUrl').fill('http://127.0.0.1:9');
  await save.click();
  await expect(dialog).toBeHidden();
  await navigateByMenu(page, '游戏区服', '区服');
  const server = dialog.getByRole('textbox', { name: '游戏服务器版本号' });
  const client = dialog.getByRole('textbox', { name: '客户端版本' });
  // joint-fixtures 正常回归应用预置的有效分包。
  const packageName = 'com.e2e.pkg.alpha';
  const versions = [
    { serverVersion: '1.02.3', appVersion: '4.5.60', bound: false },
    { serverVersion: '1.02.3', appVersion: '4.5.60', bound: true },
    { serverVersion: '', appVersion: '2.3.4', bound: false },
    { serverVersion: '3.4.5', appVersion: '', bound: false },
    { serverVersion: '', appVersion: '', bound: false },
  ];
  for (const [index, { serverVersion, appVersion, bound }] of versions.entries()) {
    const name = classification + '-' + index;
    if (bound) {
      await page.getByRole('button', { name: '深色模式' }).click();
      await expect(page.locator('html')).toHaveClass(/dark/);
    }
    await add.click();
    await expect(dialog.locator('label').filter({ hasText: /游戏服务器版本号|客户端版本/ }).locator('.form-label-required')).toHaveCount(0);
    await expect(server).toHaveValue('');
    await expect(client).toHaveValue('');
    await field('name').fill(name);
    await field('description').fill(name);
    await field('httpManageUrl').fill('http://127.0.0.1:9');
    await field('tcpSocketUrl').fill('tcp://127.0.0.1:9');
    await field('webSocketUrl').fill('ws://127.0.0.1:9');
    await field('serverType').fill('Game');
    await dialog.getByRole('spinbutton').fill('100');
    for (const placeholder of ['请选择服务器状态', '请选择语言', '请选择大区分类名称']) {
      await dialog.getByText(placeholder, { exact: true }).click();
      if (placeholder === '请选择大区分类名称') {
        await page.getByRole('option', { name: classification, exact: true }).click();
      } else {
        await page.getByRole('option').first().click();
      }
    }
    await pickDateTime(page, 1);
    await pickDateTime(page, 6);
    if (bound) {
      await dialog.getByText('请选择分包（可选）', { exact: true }).click();
      await page.getByRole('option').filter({ hasText: packageName }).click();
    }
    let revision = 0;
    let latestRowVersion: string | undefined;
    let packageIdentifier: string | null = null;
    const saveAndReopen = async (action: 'add' | 'update', serverValue: string, clientValue: string) => {
      if (await server.inputValue() !== serverValue) await server.fill(serverValue);
      if (await client.inputValue() !== clientValue) await client.fill(clientValue);
      const mutation = page.waitForResponse(origin + '/api/gameArea/' + action);
      const listing = page.waitForResponse(origin + '/api/gameArea/page');
      await save.click();
      const response = await mutation;
      const expected = { serverVersion: serverValue, appVersion: clientValue };
      const payload = response.request().postDataJSON();
      expect(payload).toMatchObject(expected);
      if (action === 'update') expect(payload.rowVersion).toBe(latestRowVersion);
      if (action === 'add' && bound) {
        expect(payload.packageId).toMatch(/^[1-9]\d*$/);
        packageIdentifier = payload.packageId;
      }
      expect(payload.packageId).toBe(packageIdentifier);
      expect(response.status()).toBe(200);
      expect(await response.json()).toMatchObject({ code: 0 });
      const result = await (await listing).json();
      const items = readField(result.data, 'items') as unknown[];
      const row = items.find(item => readField(item, 'name') === name);
      expect(readField(row, 'packageId') ?? null).toBe(packageIdentifier);
      const rowVersion = readField(row, 'rowVersion');
      expect(rowVersion).toMatch(/^\d+$/);
      expect(rowVersion).not.toBe(latestRowVersion);
      latestRowVersion = String(rowVersion);
      expect(readField(row, 'serverVersion')).toBe(serverValue);
      expect(readField(row, 'appVersion')).toBe(clientValue);
      await expect(dialog).toBeHidden();
      await page.locator('tbody tr').filter({ hasText: name }).getByText('编辑', { exact: true }).click();
      await expect(server).toHaveValue(serverValue);
      await expect(client).toHaveValue(clientValue);
      await expect(dialog.locator('.p-select-label').filter({ hasText: bound ? packageName : '请选择分包（可选）' })).toHaveCount(1);
      await server.scrollIntoViewIfNeeded();
      await shot(page, action + '-versions-' + index + '-' + revision++);
      if (index === versions.length - 1) {
        await page.setViewportSize({ width: 390, height: 844 });
        for (const input of [server, client]) {
          await input.scrollIntoViewIfNeeded();
          await expect(input).toBeInViewport({ ratio: 0.95 });
        }
        await shot(page, 'versions-mobile');
      }
    };
    await saveAndReopen('add', serverVersion, appVersion);
    if (serverVersion && appVersion) {
      await saveAndReopen('update', serverVersion, appVersion);
      await saveAndReopen('update', '', appVersion);
      await saveAndReopen('update', '7.8.9', appVersion);
      await saveAndReopen('update', '7.8.9', '');
      await saveAndReopen('update', '7.8.9', '9.8.7');
      await saveAndReopen('update', '', '');
    }
    await dialog.getByRole('button', { name: '取消', exact: true }).click();
    await expect(dialog).toBeHidden();
  }
});
