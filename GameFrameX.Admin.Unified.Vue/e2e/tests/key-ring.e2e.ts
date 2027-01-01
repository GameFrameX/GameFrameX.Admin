import { waitForApiResponse } from './api-response';
import { expect } from '@playwright/test';
import { test } from './anonymous';
import { navigateByMenu, selectTestApplication, shot, signIn } from './helpers';
import { isolatedAdminOrigin } from './admin-stack';

// 一次性回显不进入 trace 或截图。
test.use({ trace: 'off' });

for (const [menu, route, prefix, rejectionCode] of [
  ['传输签名密钥', 'AppSignatureKey', 'signature-', '20300003'],
  ['会话密钥', 'SessionKey', 'session-', '20300005'],
]) {
  test(menu + '管理与一次性回显', async ({ page }) => {
    isolatedAdminOrigin();
    await signIn(page, process.env.E2E_ACCOUNT!, process.env.E2E_PASSWORD!);
    await selectTestApplication(page);
    const responseFor = (action: string) => waitForApiResponse(page, route + '/' + action);
    const initial = responseFor('Page');
    await navigateByMenu(page, menu, 'C 端交付');
    expect((await (await initial).json()).code).toBe(0);
    const dialog = page.getByRole('dialog');
    const submit = async (action: string) => {
      const response = responseFor(action);
      const refresh = responseFor('Page');
      if (action === 'Add' && route === 'SessionKey') {
        await dialog.getByLabel('备注', { exact: true }).press('Enter');
      } else {
        await dialog.getByRole('button', { name: '确定', exact: true }).click();
      }
      expect((await (await response).json()).code).toBe(0);
      expect((await (await refresh).json()).code).toBe(0);
    };
    const readOnce = async () => {
      const reveal = page.getByRole('dialog', { name: '密钥一次性回显' });
      await expect(reveal).toBeVisible();
      const kid = await reveal.getByLabel('Key ID', { exact: true }).inputValue();
      expect(kid.startsWith(prefix)).toBe(true);
      const secret = await reveal.getByLabel('密钥', { exact: true }).inputValue();
      expect(/^[a-f0-9]{64}$/.test(secret)).toBe(true);
      await reveal.getByRole('button', { name: '我已保存' }).click();
      await expect(reveal).toHaveCount(0);
      const row = page.locator('tbody tr').filter({ hasText: kid });
      await expect(row).toContainText('******');
      return row;
    };
    await page.getByRole('button', { name: '新增', exact: true }).click();
    await expect(dialog).toContainText(menu);
    await expect(dialog).toHaveCSS('opacity', '1');
    await shot(page, route + '-add');
    // 只延迟放行，不读取或记录含一次性密钥的响应。
    const endpoint = '**/api/' + route + '/Add';
    let release!: () => void;
    const pending = new Promise<void>(resolve => { release = resolve; });
    let attempts = 0;
    await page.route(endpoint, async request => {
      attempts++;
      await pending;
      await request.continue();
    });
    const submission = submit('Add');
    try {
      await expect.poll(() => attempts).toBe(1);
      await expect(dialog.getByRole('button', { name: '取消', exact: true })).toBeDisabled();
      await expect(dialog.getByRole('button', { name: '确定', exact: true })).toBeDisabled();
      await dialog.getByLabel('备注', { exact: true }).press('Enter');
      await page.keyboard.press('Escape');
      await expect(dialog).toBeVisible();
      await shot(page, route + '-submitting');
    } finally {
      release();
      await submission;
      await page.unroute(endpoint);
    }
    expect(attempts).toBe(1);
    const row = await readOnce();
    await expect(row.locator('td').first()).toHaveCSS('text-align', 'right');
    await expect(row.locator('td').first()).toHaveClass(/tabular-nums/);
    await expect(page.locator('thead th').first()).toHaveCSS('text-align', 'right');
    await shot(page, route + '-masked');
    await row.getByRole('button', { name: '续租密钥' }).click();
    await submit('Renew');
    await row.getByRole('button', { name: '禁用' }).click();
    await expect(page.locator('.p-confirmdialog')).toContainText(prefix);
    await expect(page.locator('.p-confirmdialog')).toContainText(rejectionCode);
    await shot(page, route + '-disable-error-code');
    const disabled = responseFor('Disable');
    await page.locator('.p-confirmdialog').getByRole('button', { name: '确定' }).click();
    expect((await (await disabled).json()).code).toBe(0);
    const enabled = responseFor('Enable');
    await row.getByRole('button', { name: '启用' }).click();
    expect((await (await enabled).json()).code).toBe(0);
    await expect(row.getByRole('button', { name: '禁用' })).toBeVisible();
    await row.getByRole('button', { name: '轮换密钥' }).click();
    await submit('Rotate');
    await readOnce();
    await expect(row).toContainText('******');
    await page.getByRole('button', { name: '深色模式' }).click();
    await expect(page.locator('html')).toHaveClass(/dark/);
    await shot(page, route + '-rotated-dark');
    await page.setViewportSize({ width: 390, height: 844 });
    await page.getByRole('button', { name: '新增', exact: true }).click();
    await expect(dialog.getByLabel('备注', { exact: true })).toBeVisible();
    await expect(dialog).toHaveCSS('opacity', '1');
    expect((await dialog.boundingBox())!.width).toBeLessThanOrEqual(358);
    await shot(page, route + '-mobile');
    await dialog.getByRole('button', { name: '取消' }).click();
  });
}
