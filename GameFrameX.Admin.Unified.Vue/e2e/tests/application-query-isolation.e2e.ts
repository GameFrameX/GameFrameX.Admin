import { test, expect } from '@playwright/test';
import { navigateByMenu, shot } from './helpers';
import { readField } from './admin-stack';

// 仅供新建的独立验收栈运行；真实表单登录，夹具通过正式业务 API 创建，菜单与页面不打桩。
test.use({ storageState: { cookies: [], origins: [] } });

test('应用邮件分类读取：真实菜单仅渲染当前应用两条记录与总数', async ({ page }) => {
  test.skip(process.env.E2E_QUERY_ISOLATED !== '1', '需要显式提供独立验收栈');
  const api = process.env.E2E_ADMIN_API_URL!;
  expect(new URL(api).hostname).toBe('127.0.0.1');
  await page.goto('/#/login');
  await page.locator('#login-account').fill(process.env.E2E_SUPERADMIN_ACCOUNT!);
  await page.locator('#login-password').fill(process.env.E2E_SUPERADMIN_PASSWORD!);
  const loginReply = page.waitForResponse(response => response.url().endsWith('/api/systemAuth/login') && response.request().method() === 'POST');
  await page.locator('.login-submit').click();
  const login = await (await loginReply).json();
  expect(login.code).toBe(0);
  const token: string = login.data.accessToken ?? login.data.AccessToken;
  expect(typeof token).toBe('string');
  await expect(page).toHaveURL(/#\/application-context/);
  await expect(page.getByRole('status').getByText('暂无已授权应用', { exact: true })).toBeVisible();
  const suffix = Date.now().toString(36);
  const post = async (route: string, data: unknown, applicationId?: number) => {
    const response = await page.request.post(`${api}/api/${route}`, {
      headers: { Authorization: `Bearer ${token}`, ...(applicationId ? { 'X-Application-Id': String(applicationId) } : {}) },
      data,
    });
    expect(response.status(), route).toBe(200);
    const result = await response.json();
    expect(result.code, route).toBe(0);
    return result.data;
  };
  const own = await post('application/add', { name: `query-A-${suffix}`, code: `queryA${suffix}` });
  const other = await post('application/add', { name: `query-B-${suffix}`, code: `queryB${suffix}` });
  const ownId: number = own.id ?? own.Id;
  const otherId: number = other.id ?? other.Id;
  const expected = [`query-A-one-${suffix}`, `query-A-two-${suffix}`];
  const secret = `query-B-secret-${suffix}`;
  for (const name of expected) {
    await post('gameMailTemplateCategory/add', { name, description: '隔离读取验收', icon: 'mail', isEnabled: true }, ownId);
  }
  await post('gameMailTemplateCategory/add', { name: secret, description: '其他应用不可见', icon: 'mail', isEnabled: true }, otherId);
  await page.reload();
  await page.getByRole('combobox', { name: '选择应用', exact: true }).click();
  await page.getByRole('option', { name: `query-A-${suffix}`, exact: true }).click();
  const requested = page.waitForResponse(response => response.url().endsWith('/api/gameMailTemplateCategory/page') && response.request().method() === 'POST');
  await navigateByMenu(page, '模板分类', '内容运营');
  const response = await requested;
  expect(response.request().headers()['x-application-id']).toBe(String(ownId));
  expect(response.status()).toBe(200);
  const envelope = await response.json();
  expect(envelope.code).toBe(0);
  const total = envelope.data.total ?? envelope.data.Total;
  const items: { name?: string; Name?: string }[] = envelope.data.items ?? envelope.data.Items;
  expect(total).toBe(2);
  const names = items.map(row => row.name ?? row.Name).sort();
  expect(names).toEqual(expected);
  await test.info().attach('application-read-request', {
    body: JSON.stringify({ method: response.request().method(), path: new URL(response.url()).pathname, applicationId: response.request().headers()['x-application-id'], total, names }),
    contentType: 'application/json',
  });
  const table = page.locator('.p-datatable-tbody');
  for (const name of expected) await expect(table.getByText(name, { exact: true })).toBeVisible();
  await expect(table.getByText(secret, { exact: true })).toHaveCount(0);
  await expect(table.locator('tr')).toHaveCount(2);
  await shot(page, 'application-query-two-visible-rows');
  test.info().annotations.push({ type: 'scope-proof', description: '实际页面 POST、目标应用头、分页 total=2、两个 A 标记在 DOM，B 标记不在 DOM' });

  const channel = async (name: string, application: number, enabled: boolean) => post('channelDefinition/add', {
    name, code: name, description: '渠道可见性验收', platformCode: 'all', isEnabled: enabled,
  }, application);
  await channel(expected[0], ownId, true);
  await channel(expected[1], ownId, false);
  await channel(secret, otherId, false);
  const removed = await channel('removed-' + suffix, ownId, true);
  await post('channelDefinition/delete', { id: readField(removed, 'id'), rowVersion: readField(removed, 'rowVersion') }, ownId);
  const channelReply = (action: string) => page.waitForResponse(r =>
    new URL(r.url()).pathname === '/api/channelDefinition/' + action && r.request().method() === 'POST');
  const readChannels = async (reply: ReturnType<typeof channelReply>) => {
    const response = await reply;
    expect(response.status()).toBe(200);
    expect(response.request().headers()['x-application-id']).toBe(String(ownId));
    const envelope = await response.json();
    expect(envelope.code).toBe(0);
    expect(readField(envelope.data, 'total')).toBe(2);
    const rows = readField(envelope.data, 'items') as unknown[];
    expect(rows.map(r => readField(r, 'name')).sort()).toEqual(expected);
    return rows.find(r => readField(r, 'name') === expected[1]);
  };
  const initial = channelReply('page');
  await navigateByMenu(page, '渠道定义', 'C 端交付');
  expect(readField(await readChannels(initial), 'isEnabled')).toBe(false);
  const disabled = table.getByRole('row').filter({ hasText: expected[1] });
  await expect(disabled).toBeVisible();
  await expect(table.getByRole('row')).toHaveCount(2);
  await expect(table).not.toContainText(secret);
  await expect(table).not.toContainText('removed-' + suffix);
  await shot(page, 'disabled-channel-visible');
  await disabled.getByRole('button', { name: '编辑', exact: true }).click();
  const dialog = page.getByRole('dialog');
  const toggle = dialog.locator('.p-toggleswitch').last();
  await expect(toggle.locator('input')).not.toBeChecked();
  await toggle.click();
  const update = channelReply('update');
  const refresh = channelReply('page');
  await dialog.getByRole('button', { name: '确定', exact: true }).click();
  const updated = await update;
  expect(updated.status()).toBe(200);
  expect(updated.request().headers()['x-application-id']).toBe(String(ownId));
  expect((await updated.json()).code).toBe(0);
  expect(readField(await readChannels(refresh), 'isEnabled')).toBe(true);
  await expect(disabled.getByText('是', { exact: true })).toBeVisible();
  await shot(page, 'reenabled-channel');
});
