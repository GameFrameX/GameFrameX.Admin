import { expect, type Page } from '@playwright/test';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { dirname } from 'node:path';
import { navigateByMenu, selectTestApplication, shot } from './helpers';

// 授权通过应用管理/成员页面完成；本文件不写角色或成员数据库，不代发权限请求。
export function readField(value: unknown, name: string): unknown {
  if (!value || typeof value !== 'object') return undefined;
  const record = value as Record<string, unknown>;
  return record[name] ?? record[name[0].toUpperCase() + name.slice(1)];
}

export function isolatedAdminOrigin(): string {
  for (const name of ['E2E_APP_URL', 'E2E_ADMIN_API_URL']) {
    const value = process.env[name];
    if (!value) throw new Error(`${name} 必须显式指向 C406 隔离栈`);
    const url = new URL(value);
    if (!['127.0.0.1', 'localhost', '[::1]'].includes(url.hostname)
      || !url.port || ['20800', '20802', '20806', '20808', '5432'].includes(url.port)) {
      throw new Error(`${name} 必须使用本机隔离端口，不能使用共享栈`);
    }
  }
  return new URL(process.env.E2E_ADMIN_API_URL!).origin;
}

export const REVIEWER_CREDENTIALS_FILE = 'e2e/.e2e/state/reviewer-credentials.json';

// 通过账号管理页面创建平台账号并取回初始口令。应用成员关系由用例另行授予。
export async function preparePlatformAccount(page: Page, account: string, realName: string): Promise<string> {
  await navigateByMenu(page, '账号管理', '系统');
  const table = page.locator('.p-datatable-tbody');
  await expect(table).toBeVisible({ timeout: 20_000 });

  const search = page.locator('label:has-text("账号")').locator('..').locator('input');
  await search.fill(account);
  await page.getByRole('button', { name: '查询', exact: true }).click();
  await page.waitForTimeout(600);
  const existingRow = table.locator('tr').filter({ hasText: account });
  if (await existingRow.count() === 0) {
    await page.getByRole('button', { name: '新增', exact: true }).click();
    const dialog = page.locator('.p-dialog:visible').first();
    await expect(dialog).toBeVisible();
    // BaseEditDialog 自带隐藏 id 输入，按占位符定位可见业务输入
    await dialog.getByPlaceholder('账号名称').fill(account);
    await dialog.getByPlaceholder('真实姓名').fill(realName);
    await dialog.getByPlaceholder('手机号码').fill('13800000002');
    // 生日（必填）：DatePicker 直接键入固定日期后失焦（对话框含出生/入职两个日期框，按占位符区分）
    const birthday = dialog.getByRole('combobox', { name: '出生日期' });
    await birthday.fill('1990-01-01');
    await birthday.press('Enter');
    // sys_admin 只提供平台动作；业务授权随后经正式应用成员页独立授予。
    await dialog.locator('.p-multiselect').click();
    await page.getByRole('option', { name: /sys_admin|系统管理员/ }).first().click();
    await page.keyboard.press('Escape');
    await dialog.getByRole('button', { name: '确定', exact: true }).click();
    await expect(dialog).toBeHidden({ timeout: 20_000 });
    await page.waitForTimeout(600);
  }

  // 重置密码 → toast 回读明文口令（产品路径；口令只落 state 目录，不进证据）
  await search.fill(account);
  await page.getByRole('button', { name: '查询', exact: true }).click();
  await page.waitForTimeout(600);
  const row = table.locator('tr').filter({ hasText: account }).first();
  await expect(row).toBeVisible();
  // 重置密码在行内「更多」弹出菜单（图标按钮无可访问名，是行内第二个按钮）；
  // PrimeVue popup 菜单带过渡动画，偶发开合竞态，允许再点一次按钮重开
  const menuItem = page.getByRole('menuitem', { name: '重置密码' });
  const confirmation = page.locator('.p-confirmdialog:visible');
  for (let attempt = 0; attempt < 3; attempt += 1) {
    await row.getByRole('button').nth(1).click();
    try {
      await menuItem.click({ timeout: 5_000 });
      await expect(confirmation).toContainText(account, { timeout: 3_000 });
      break;
    } catch (error) {
      if (attempt === 2) throw error;
    }
  }
  await confirmation.getByRole('button', { name: '确定', exact: true }).click();
  const toast = page.locator('.p-toast-message-text').filter({ hasText: '密码重置成功为' });
  await expect(toast).toBeVisible({ timeout: 15_000 });
  const toastText = (await toast.innerText()).trim();
  const match = toastText.match(/[:：]\s*(\S+)\s*$/);
  expect(match, '重置密码响应应包含初始口令，内容不写入报告').toBeTruthy();
  const password = match![1];

  await expect(toast).toBeHidden({ timeout: 15_000 });
  return password;
}

export async function ensureMergeReviewer(page: Page, account: string, realName: string): Promise<void> {
  const password = await preparePlatformAccount(page, account, realName);
  await mkdir(dirname(REVIEWER_CREDENTIALS_FILE), { recursive: true, mode: 0o700 });
  await writeFile(REVIEWER_CREDENTIALS_FILE, JSON.stringify({ account, password }, null, 2), { encoding: 'utf-8', mode: 0o600 });
}

// 合服用例读取复核人凭证：环境变量优先，回落到 setup 写入的 state 文件。
export async function readMergeReviewerCredentials(): Promise<{ account: string; password: string }> {
  const account = process.env.E2E_MERGE_REVIEWER_ACCOUNT;
  const password = process.env.E2E_MERGE_REVIEWER_PASSWORD;
  if (account && password) {
    return { account, password };
  }
  const raw = await readFile(REVIEWER_CREDENTIALS_FILE, 'utf-8');
  const parsed = JSON.parse(raw) as { account: string; password: string };
  expect(parsed.account, '复核人凭证文件缺少账号').toBeTruthy();
  expect(parsed.password, '复核人凭证文件缺少口令').toBeTruthy();
  return parsed;
}

export async function findAccountId(page: Page, account: string): Promise<string> {
  await navigateByMenu(page, '账号管理', '系统');
  await page.locator('label:has-text("账号")').locator('..').locator('input').fill(account);
  const pending = page.waitForResponse(response => response.url().includes('/api/user/page') && response.request().method() === 'POST');
  await page.getByRole('button', { name: '查询', exact: true }).click();
  const response = await pending;
  expect(response.ok()).toBe(true);
  const envelope = await response.json();
  expect(envelope.code).toBe(0);
  const items = readField(envelope.data, 'items') as unknown[];
  const user = items.find(item => readField(item, 'account') === account);
  expect(user, '账号管理实际查询必须返回目标账号').toBeTruthy();
  await expect(page.getByRole('row').filter({ hasText: account })).toBeVisible();
  return String(readField(user, 'id'));
}

export async function grantTestApplicationAdministrator(page: Page, userId: string, account: string): Promise<void> {
  await navigateByMenu(page, '应用成员', '系统');
  const pendingRoles = page.waitForResponse(response => response.url().includes('/api/applicationMember/grantableRoles'));
  await page.getByRole('button', { name: '授予角色', exact: true }).first().click();
  const rolesResponse = await pendingRoles;
  expect(rolesResponse.ok()).toBe(true);
  const roles = (await rolesResponse.json()).data as unknown[];
  const administrator = roles.find(role => /应用管理员/.test(String(readField(role, 'name'))));
  expect(administrator, '显式授权使用正式应用管理员模板').toBeTruthy();
  const dialog = page.getByRole('dialog', { name: '授予角色', exact: true });
  await dialog.getByLabel('已有后台账号 ID', { exact: true }).fill(userId);
  await dialog.locator('.p-multiselect').click();
  await page.getByRole('option', { name: String(readField(administrator, 'name')), exact: true }).click();
  await dialog.locator('.p-multiselect-dropdown').click();
  await expect(page.locator('.p-multiselect-overlay:visible')).toHaveCount(0);
  const pending = page.waitForResponse(response => response.url().includes('/api/applicationMember/grant'));
  await dialog.getByRole('button', { name: '保存', exact: true }).click();
  const response = await pending;
  expect(response.ok()).toBe(true);
  expect((await response.json()).code).toBe(0);
  expect(response.request().postDataJSON().userId).toBe(userId);
  await expect(dialog).toBeHidden();
  await selectTestApplication(page);
  await navigateByMenu(page, '应用成员', '系统');
  // 精确匹配账号单元格：superadmin 等包含 admin 的账号名不得被误命中。
  await expect(page.getByRole('row').filter({ has: page.getByRole('cell', { name: account, exact: true }) })).toBeVisible();
  await shot(page, 'explicit-application-member-grant');
}

export async function createTestApplication(page: Page): Promise<void> {
  const name = process.env.E2E_APPLICATION_NAME;
  if (!name) throw new Error('E2E_APPLICATION_NAME 必须指定本组独占应用');
  await navigateByMenu(page, '应用管理', '系统');
  const row = page.getByRole('row').filter({ hasText: name });
  if (!(await row.count())) {
    await page.getByRole('button', { name: '创建应用', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: '创建应用', exact: true });
    await dialog.getByLabel('应用名称', { exact: true }).fill(name);
    await dialog.getByLabel('应用编码', { exact: true }).fill('C415_HARNESS_A');
    const pending = page.waitForResponse(response => response.url().includes('/api/application/add'));
    await dialog.getByRole('button', { name: '保存', exact: true }).click();
    const response = await pending;
    expect(response.ok()).toBe(true);
    expect((await response.json()).code).toBe(0);
    await expect(dialog).toBeHidden();
  }
  await selectTestApplication(page, name);
}

