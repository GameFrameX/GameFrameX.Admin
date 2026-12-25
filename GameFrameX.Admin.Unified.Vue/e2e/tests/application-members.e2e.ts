import { test, expect, type Page } from '@playwright/test';
import { navigateByMenu, shot } from './helpers';

test.use({ storageState: { cookies: [], origins: [] } });

async function signIn(page: Page, account: string, password: string) {
  await page.goto('/#/login');
  await page.locator('#login-account').fill(account);
  await page.locator('#login-password').fill(password);
  const pending = apiResponse(page, 'systemAuth/login');
  await page.locator('.login-submit').click();
  expect((await pending).status()).toBe(200);
  await expect(page).not.toHaveURL(/#\/login/);
  await expect(page.locator('.p-panelmenu')).toBeVisible();
}

function apiResponse(page: Page, path: string) {
  return page.waitForResponse(response => response.url().includes(`/api/${path}`) && response.request().method() === 'POST');
}

type RequestEvidence = { session: string; path: string; status: number; body: unknown };
function recordRequests(page: Page, session: string, evidence: RequestEvidence[]) {
  page.on('response', response => {
    const path = new URL(response.url()).pathname;
    if (!/^\/api\/application(?:\/|Member\/)/.test(path)) return;
    evidence.push({ session, path, status: response.status(), body: response.request().postDataJSON() });
  });
}
async function applications(page: Page) {
  await navigateByMenu(page, '应用管理', '系统');
  await expect(page.getByRole('heading', { name: '应用管理', exact: true })).toBeVisible();
}
async function createApplication(page: Page, name: string) {
  await applications(page);
  await page.getByRole('button', { name: '创建应用', exact: true }).click();
  const dialog = page.getByRole('dialog', { name: '创建应用', exact: true });
  await dialog.getByLabel('应用名称', { exact: true }).fill(name);
  await dialog.getByLabel('应用编码', { exact: true }).fill(name);
  const pending = apiResponse(page, 'application/add');
  await dialog.getByRole('button', { name: '保存', exact: true }).click();
  const response = await pending;
  expect(response.status()).toBe(200);
  const envelope = await response.json();
  expect(envelope.code).toBe(0);
  await expect(dialog).toBeHidden();
  await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toContainText(name);
  await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toBeEnabled();
  await applications(page);
  await expect(page.getByRole('row').filter({ hasText: name }).getByRole('button', { name: '当前应用', exact: true })).toBeVisible();
  const applicationId = envelope.data.id ?? envelope.data.Id;
  expect(typeof applicationId).toBe('string');
  const header = page.getByRole('columnheader', { name: '应用 ID', exact: true });
  const cell = page.getByRole('row').filter({ hasText: name }).getByRole('cell').first();
  await expect(header).toHaveCSS('text-align', 'right');
  await expect(cell).toHaveCSS('text-align', 'right');
  await expect(cell).toHaveText(applicationId);
  return applicationId;
}
async function selectApplication(page: Page, name: string) {
  await applications(page);
  const row = page.getByRole('row').filter({ hasText: name });
  await expect(row).toBeVisible();
  if (await row.getByRole('button', { name: '选择应用', exact: true }).count()) {
    const pending = apiResponse(page, 'application/myList');
    await row.getByRole('button', { name: '选择应用', exact: true }).click();
    expect((await pending).status()).toBe(200);
    await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toContainText(name);
    await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toBeEnabled();
    await applications(page);
  }
  await expect(page.getByRole('row').filter({ hasText: name }).getByRole('button', { name: '当前应用', exact: true })).toBeVisible();
}
async function grantAdministrator(page: Page, accountId: string, account: string, applicationId: string) {
  await navigateByMenu(page, '应用成员', '系统');
  const pending = apiResponse(page, 'applicationMember/page');
  await page.locator('.application-members').getByRole('button', { name: '刷新', exact: true }).click();
  const listed = await pending;
  expect(listed.request().postDataJSON().applicationId).toBe(applicationId);
  expect(listed.status()).toBe(200);
  const templates = apiResponse(page, 'applicationMember/grantableRoles');
  await page.getByRole('button', { name: '授予角色', exact: true }).first().click();
  const rolesResponse = await templates;
  expect(rolesResponse.status()).toBe(200);
  const rolesEnvelope = await rolesResponse.json();
  const roles: { id?: string; Id?: string; name?: string; Name?: string }[] = rolesEnvelope.data;
  const administrator = roles.find(role => /应用管理员/.test(role.name ?? role.Name ?? ''));
  expect(administrator, '正式可授权模板必须包含应用管理员').toBeTruthy();
  const dialog = page.getByRole('dialog', { name: '授予角色', exact: true });
  await dialog.getByLabel('已有后台账号 ID', { exact: true }).fill(accountId);
  await dialog.getByRole('combobox').press('ArrowDown');
  await page.getByRole('option', { name: administrator!.name ?? administrator!.Name!, exact: true }).click();
  await dialog.locator('.p-dialog-title').click();
  const granted = apiResponse(page, 'applicationMember/grant');
  const refreshed = apiResponse(page, 'application/myList');
  await dialog.getByRole('button', { name: '保存', exact: true }).click();
  const response = await granted;
  expect(response.status()).toBe(200);
  expect(response.request().postDataJSON()).toMatchObject({ applicationId, userId: accountId });
  await expect(dialog).toBeHidden();
  expect((await refreshed).status()).toBe(200);
  await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toBeEnabled();
  await navigateByMenu(page, '应用成员', '系统');
  await expect(page.getByRole('row').filter({ hasText: account })).toBeVisible();
}

test('应用与成员：真实创建、跨应用授予、已有会话切换及单应用撤权', async ({ page: initialPage, browser }) => {
  test.skip(process.env.E2E_APPLICATION_MEMBERS_ISOLATED !== '1', '仅在显式启用的独占新库运行成员写入验收');
  test.setTimeout(360_000);
  expect(process.env.E2E_ACCOUNT, '必须提供独占新库账号').toBeTruthy();
  expect(process.env.E2E_SUPERADMIN_ACCOUNT).toBeTruthy();
  const account = process.env.E2E_ACCOUNT!;
  const evidence: RequestEvidence[] = [];
  recordRequests(initialPage, 'existing-account', evidence);
  await signIn(initialPage, account, process.env.E2E_PASSWORD!);
  await applications(initialPage);
  await expect(initialPage.getByText('尚未获得应用授权，请联系应用管理员。', { exact: true })).toBeVisible();
  await expect(initialPage.getByRole('link', { name: '应用成员', exact: true })).toHaveCount(0);
  await shot(initialPage, 'zero-authorized-applications');

  const context = await browser.newContext({ baseURL: process.env.E2E_APP_URL, locale: 'zh-CN', storageState: { cookies: [], origins: [] } });
  const owner = await context.newPage();
  const page = await browser.newPage({ baseURL: process.env.E2E_APP_URL, locale: 'zh-CN', storageState: { cookies: [], origins: [] } });
  recordRequests(page, 'fresh-login', evidence);
  recordRequests(owner, 'application-owner', evidence);
  try {
    await signIn(owner, process.env.E2E_SUPERADMIN_ACCOUNT!, process.env.E2E_SUPERADMIN_PASSWORD!);
    const accounts = apiResponse(owner, 'user/page');
    await navigateByMenu(owner, '账号管理', '系统');
    expect((await accounts).status()).toBe(200);
    const row = owner.getByRole('row').filter({ hasText: account });
    await expect(row).toBeVisible();
    const accountId = (await row.getByRole('cell').first().innerText()).trim();
    expect(accountId).toMatch(/^[1-9]\d*$/);
    const stamp = Date.now();
    const nameA = `members-A-${stamp}`;
    const nameB = `members-B-${stamp}`;
    const applicationA = await createApplication(owner, nameA);
    await shot(owner, 'application-A-created');
    await grantAdministrator(owner, accountId, account, applicationA);
    await shot(owner, 'application-A-member-granted');
    const applicationB = await createApplication(owner, nameB);
    // 从无历史偏好的登录态核对默认应用，B 此时尚未授权。
    await initialPage.close();
    await signIn(page, account, process.env.E2E_PASSWORD!);
    await expect(page.getByRole('combobox', { name: '选择应用', exact: true })).toContainText(nameA);
    const sidebar = await page.locator('.p-panelmenu').first().elementHandle();
    await applications(page);
    expect(await sidebar?.evaluate(element => element.isConnected)).toBe(true);
    await expect(page.getByRole('row').filter({ hasText: nameB })).toHaveCount(0);
    await expect(page.getByRole('cell', { name: applicationA, exact: true })).toBeVisible();
    await shot(page, 'authorized-A-only');
    const allowed = apiResponse(page, 'applicationMember/page');
    await navigateByMenu(page, '应用成员', '系统');
    const request = (await allowed).request();
    const forbidden = await page.request.post(request.url(), {
      headers: { authorization: request.headers().authorization },
      data: { ...request.postDataJSON(), applicationId: applicationB },
    });
    expect(forbidden.status()).toBe(404);
    await grantAdministrator(owner, accountId, account, applicationB);
    await shot(owner, 'application-B-member-granted');
    const roleRevoked = apiResponse(owner, 'applicationMember/revoke');
    const roleRefreshed = apiResponse(owner, 'application/myList');
    await owner.getByRole('row').filter({ hasText: account }).getByRole('button', { name: /^撤销 应用管理员/ }).click();
    await owner.locator('.p-confirmdialog:visible').getByRole('button', { name: /确定|确认/ }).click();
    const roleRevokeResponse = await roleRevoked;
    expect(roleRevokeResponse.status()).toBe(200);
    expect(roleRevokeResponse.request().postDataJSON().roleIds).toHaveLength(1);
    expect((await roleRefreshed).status()).toBe(200);
    await expect(owner.getByRole('combobox', { name: '选择应用', exact: true })).toBeEnabled();
    await navigateByMenu(owner, '应用成员', '系统');
    await expect(owner.getByRole('row').filter({ hasText: account })).toHaveCount(0);
    await shot(owner, 'single-role-revoked');
    await grantAdministrator(owner, accountId, account, applicationB);

    await applications(page);
    await page.locator('.application-management').getByRole('button', { name: '刷新', exact: true }).click();
    await selectApplication(page, nameA);
    const memberA = apiResponse(page, 'applicationMember/page');
    await navigateByMenu(page, '应用成员', '系统');
    expect((await memberA).request().postDataJSON().applicationId).toBe(applicationA);
    await expect(page.getByRole('row').filter({ hasText: account })).toBeVisible();
    await selectApplication(page, nameB);
    const memberB = apiResponse(page, 'applicationMember/page');
    await navigateByMenu(page, '应用成员', '系统');
    expect((await memberB).request().postDataJSON().applicationId).toBe(applicationB);
    await expect(page.getByRole('row').filter({ hasText: account })).toBeVisible();
    await shot(page, 'existing-account-B-members');
    await selectApplication(page, nameA);
    await navigateByMenu(page, '应用成员', '系统');
    await selectApplication(owner, nameA);
    await navigateByMenu(owner, '应用成员', '系统');
    await owner.getByRole('row').filter({ hasText: account }).getByRole('button', { name: '撤销成员授权', exact: true }).click();
    const revoked = apiResponse(owner, 'applicationMember/revoke');
    const revokeRefreshed = apiResponse(owner, 'application/myList');
    await owner.locator('.p-confirmdialog:visible').getByRole('button', { name: /确定|确认/ }).click();
    expect((await revoked).status()).toBe(200);
    expect((await revokeRefreshed).status()).toBe(200);
    await expect(owner.getByRole('combobox', { name: '选择应用', exact: true })).toBeEnabled();
    await navigateByMenu(owner, '应用成员', '系统');
    await expect(owner.getByRole('row').filter({ hasText: account })).toHaveCount(0);
    await shot(owner, 'application-A-member-revoked');

    const denied = apiResponse(page, 'applicationMember/page');
    await page.locator('.application-members').getByRole('button', { name: '刷新', exact: true }).click();
    expect((await denied).status()).toBe(404);
    await expect(page.getByRole('link', { name: '应用成员', exact: true })).toHaveCount(0);
    await applications(page);
    await expect(page.getByRole('row').filter({ hasText: nameA })).toHaveCount(0);
    await expect(page.getByRole('row').filter({ hasText: nameB })).toBeVisible();
    await shot(page, 'revoked-A-cleared-B-retained');
    await selectApplication(page, nameB);
    await navigateByMenu(page, '应用成员', '系统');
    await expect(page.getByRole('row').filter({ hasText: account })).toBeVisible();
    await shot(page, 'B-membership-unaffected');
  } finally {
    await test.info().attach('application-member-requests', { body: Buffer.from(JSON.stringify(evidence, null, 2)), contentType: 'application/json' });
    await page.close();
    await context.close();
  }
});
