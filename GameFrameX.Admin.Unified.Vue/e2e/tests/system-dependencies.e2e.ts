import { readFile } from 'node:fs/promises';
import { expect, test, type Locator, type Page, type Response } from '@playwright/test';
import { readField } from './admin-stack';
import { anonPage, navigateByMenu, shot, signIn, superadminPage, userMenuButton } from './helpers';

// 密码重置和重新登录使用同一临时口令，测试报告通过显式截图留证。
test.use({ trace: 'off' });

const visibleDialog = (page: Page) => page.locator('.p-dialog:visible').last();
const button = (scope: Page | Locator, name: string) => scope.getByRole('button', { name, exact: true });
const tableRow = (scope: Page | Locator, text: string) => scope.locator('.p-datatable-tbody tr').filter({ hasText: text });
const confirmation = (page: Page) => page.locator('.p-confirmdialog:visible');

function responseFor(page: Page, path: string, method = 'POST', matches?: (response: Response) => boolean) {
  return page.waitForResponse(response =>
    new URL(response.url()).pathname === `/api/${path}`
    && response.request().method() === method
    && (!matches || matches(response)),
  );
}

async function success(response: Response): Promise<unknown> {
  expect(response.ok(), new URL(response.url()).pathname).toBe(true);
  const body: unknown = await response.json();
  expect(readField(body, 'code'), new URL(response.url()).pathname).toBe(0);
  return readField(body, 'data');
}

async function submit(page: Page, path: string, scope = visibleDialog(page)) {
  const [result] = await Promise.all([responseFor(page, path), button(scope, '确定').click()]);
  const data = await success(result);
  return { data, payload: result.request().postDataJSON() as unknown };
}

test('字典类型隔离子项，同一类型刷新后读回修改值', async ({ browser }) => {
  const page = await superadminPage(browser);
  try {
    const marker = Date.now().toString(36);
    const first = `gfx_dictionary_a_${marker}`;
    const second = `gfx_dictionary_b_${marker}`;
    const child = `gfx_value_${marker}`;
    await page.goto('/');
    await navigateByMenu(page, '字典管理', '系统');

    const addType = async (code: string) => {
      await button(page, '新增').click();
      await visibleDialog(page).getByPlaceholder('字典名称').fill(code);
      await visibleDialog(page).getByPlaceholder('字典编码').fill(code);
      await submit(page, 'globalDictionaryType/add');
      await expect(visibleDialog(page)).toBeHidden();
    };
    const findType = async (code: string) => {
      await page.locator('.search-form').getByPlaceholder('字典编码').fill(code);
      const response = responseFor(page, 'globalDictionaryType/page', 'POST',
        record => readField(record.request().postDataJSON(), 'code') === code);
      await button(page.locator('.search-form'), '查询').click();
      const items = readField(await success(await response), 'items') as unknown[];
      const id = readField(items.find(item => readField(item, 'code') === code), 'id');
      expect(id).toBeTruthy();
      return String(id);
    };
    const openValues = async (code: string, id: string) => {
      const response = responseFor(page, 'globalDictionaryData/page');
      await button(tableRow(page, code), '字典值列表').click();
      const result = await response;
      expect(String(readField(result.request().postDataJSON(), 'dictionaryTypeId'))).toBe(id);
      return (readField(await success(result), 'items') as unknown[]);
    };

    await addType(first);
    await addType(second);
    const firstId = await findType(first);
    await openValues(first, firstId);
    await button(visibleDialog(page), '新增').click();
    await visibleDialog(page).getByPlaceholder('字典值').fill('修改前');
    await visibleDialog(page).getByPlaceholder('编码', { exact: true }).fill(child);
    expect(String(readField((await submit(page, 'globalDictionaryData/add')).payload, 'dictionaryTypeId'))).toBe(firstId);
    await expect(tableRow(visibleDialog(page), child)).toContainText('修改前');

    await button(tableRow(visibleDialog(page), child), '编辑').click();
    await visibleDialog(page).getByPlaceholder('字典值').fill('修改后');
    await submit(page, 'globalDictionaryData/update');
    await expect(tableRow(visibleDialog(page), child)).toContainText('修改后');
    await page.reload();

    const secondId = await findType(second);
    expect(secondId).not.toBe(firstId);
    expect(await openValues(second, secondId)).toHaveLength(0);
    await expect(tableRow(visibleDialog(page), child)).toHaveCount(0);
    await button(visibleDialog(page), '关闭').click();
    await expect(visibleDialog(page)).toBeHidden();
    await findType(first);
    const values = await openValues(first, firstId);
    expect(values.some(item => readField(item, 'code') === child && readField(item, 'value') === '修改后')).toBe(true);
    await expect(tableRow(visibleDialog(page), child)).toContainText('修改后');
    await shot(page, 'dictionary-child-isolated-after-reload');
  } finally {
    await page.context().close();
  }
});

test('角色授权正确回显，账号停用后可查回并重新启用', async ({ page, browser }) => {
  const marker = Date.now().toString(36);
  const roleName = `权限回归 ${marker}`;
  const account = `gfxuser${marker}`;
  await page.goto('/');
  await navigateByMenu(page, '角色管理', '系统');
  const catalog = responseFor(page, 'globalMenu/loginMenuTree', 'GET', r => new URL(r.url()).searchParams.get('roleUsage') === '0');
  await button(page, '新增').click();
  await success(await catalog);
  await visibleDialog(page).getByPlaceholder('角色名称').fill(roleName);
  await visibleDialog(page).getByPlaceholder('角色编码').fill(`gfx_role_${marker}`);
  const systemRoles = visibleDialog(page).getByRole('treeitem', { name: '角色管理', exact: true });
  await systemRoles.getByText('角色菜单列表', { exact: true }).click();
  const visitLog = visibleDialog(page).getByRole('treeitem', { name: 'globalLogVisit:page', exact: true });
  await visitLog.locator('.p-tree-node-label').getByText('globalLogVisit:page', { exact: true }).click();
  const created = await submit(page, 'role/add');
  const selected = (readField(created.payload, 'menuIdList') as unknown[]).map(String);
  expect(selected.length).toBeGreaterThan(1);
  await expect(visibleDialog(page)).toBeHidden();
  await page.getByPlaceholder('角色名称').fill(roleName);
  const searchRole = responseFor(page, 'role/page', 'POST',
    record => readField(record.request().postDataJSON(), 'name') === roleName);
  await button(page, '查询').click();
  await success(await searchRole);
  const roleRow = tableRow(page, roleName);
  await expect(roleRow).toBeVisible();
  const roleMenus = responseFor(page, 'role/ownMenuList', 'GET');
  const [menuResponse] = await Promise.all([roleMenus, button(roleRow, '编辑').click()]);
  const grants = (await success(menuResponse) as unknown[]).map(String);
  expect(grants.length).toBeGreaterThan(1);
  expect(grants.every(id => selected.includes(id))).toBe(true);
  await expect(visitLog).toHaveAttribute('aria-selected', 'true');
  await shot(page, 'role-grants-restored');
  await button(visibleDialog(page), '取消').click();

  await navigateByMenu(page, '账号管理', '系统');
  await button(page, '新增').click();
  await visibleDialog(page).getByPlaceholder('账号名称').fill(account);
  await visibleDialog(page).getByPlaceholder('真实姓名').fill(`权限验证 ${marker}`);
  await visibleDialog(page).getByPlaceholder('手机号码').fill(`137${String(Date.now()).slice(-8)}`);
  const birthday = page.getByRole('combobox', { name: '出生日期' });
  await birthday.fill('1990-01-01');
  await birthday.press('Enter');
  await visibleDialog(page).locator('.p-multiselect').click();
  await page.getByRole('option').filter({ hasText: roleName }).click();
  await visibleDialog(page).getByPlaceholder('真实姓名').click();
  await submit(page, 'user/add');
  await expect(visibleDialog(page)).toBeHidden();

  const findAccount = async () => {
    await page.locator('label:has-text("账号")').locator('..').locator('input').fill(account);
    const response = responseFor(page, 'user/page', 'POST',
      record => readField(record.request().postDataJSON(), 'account') === account);
    await button(page, '查询').click();
    const items = readField(await success(await response), 'items') as unknown[];
    expect(items.some(item => readField(item, 'account') === account)).toBe(true);
    await expect(tableRow(page, account)).toBeVisible();
  };
  await findAccount();
  const userRow = tableRow(page, account);
  const reset = page.getByRole('menuitem', { name: '重置密码', exact: true }).getByText('重置密码', { exact: true });
  for (let attempt = 0; attempt < 3; attempt += 1) {
    await userRow.getByRole('button').nth(1).click();
    try {
      await reset.click({ timeout: 3500 });
      await expect(confirmation(page)).toContainText(account, { timeout: 3000 });
      break;
    } catch (error) {
      if (attempt === 2) throw error;
    }
  }
  const resetData = (await submit(page, 'user/resetPwd', confirmation(page))).data;
  const password = readField(resetData, 'newPassword');
  expect(typeof password).toBe('string');

  const switchStatus = async (enabled: boolean) => {
    const response = responseFor(page, 'user/setStatus');
    await userRow.getByRole('switch').click();
    const result = await response;
    expect(readField(result.request().postDataJSON(), 'isEnabled')).toBe(enabled);
    expect(await success(result)).toBe(1);
    await findAccount();
    expect(await userRow.getByRole('switch').isChecked()).toBe(enabled);
  };
  await switchStatus(false);
  const restricted = await anonPage(browser);
  try {
    await restricted.goto('/#/login');
    await restricted.locator('#login-account').fill(account);
    await restricted.locator('#login-password').fill(String(password));
    const login = responseFor(restricted, 'systemAuth/login');
    await restricted.locator('.login-submit').click();
    expect(readField(await (await login).json(), 'code')).not.toBe(0);
    await expect(restricted).toHaveURL(/#\/login/);
    await restricted.locator('#login-password').clear();
    await shot(restricted, 'disabled-user-login-denied');

    await switchStatus(true);
    await signIn(restricted, account, String(password));
    const visits = responseFor(restricted, 'globalLogVisit/page');
    await navigateByMenu(restricted, '全局审计', '审计');
    await success(await visits);
    await expect(restricted.locator('.p-datatable')).toBeVisible();
    await expect(restricted.getByRole('button', { name: '访问日志', exact: true })).toBeVisible();
    await expect(restricted.getByRole('button', { name: '操作日志', exact: true })).toHaveCount(0);
    await expect(restricted.getByRole('link', { name: '应用审计', exact: true })).toHaveCount(0);
    await expect(button(restricted, '清空日志')).toHaveCount(0);
    await shot(restricted, 'reenabled-user-retains-granted-access');
  } finally {
    await restricted.context().close();
  }
});

test('默认存储配置用于文件上传，预览与下载读回原文件', async ({ page }, testInfo) => {
  await page.goto('/');
  const storage = responseFor(page, 'objectStorageConfig/page');
  await navigateByMenu(page, '对象存储配置', '系统');
  const configurations = readField(await success(await storage), 'items') as unknown[];
  const local = configurations.find(row => readField(row, 'provider') === 'local' && readField(row, 'isEnabled') === true);
  const configId = readField(local, 'id');
  expect(configId).toBeTruthy();
  const storageRow = tableRow(page, String(configId));
  await expect(storageRow).toContainText('默认本地存储');

  const configDetail = responseFor(page, 'objectStorageConfig/detail', 'GET');
  const configSchema = responseFor(page, 'objectStorageConfig/schema', 'GET');
  await button(storageRow, '编辑').click();
  const detailResponse = await configDetail;
  expect(new URL(detailResponse.url()).searchParams.get('id')).toBe(String(configId));
  const detail = await success(detailResponse);
  const schemaResponse = await configSchema;
  expect(new URL(schemaResponse.url()).searchParams.get('provider')).toBe('local');
  await success(schemaResponse);
  await expect(visibleDialog(page).locator('input[name="pathTemplate"]')).toHaveValue(String(readField(detail, 'pathTemplate')));
  await shot(page, 'storage-config-edit-readback');
  await button(visibleDialog(page), '取消').click();

  const connection = responseFor(page, 'objectStorageConfig/testConnection', 'GET');
  await button(storageRow, '测试连接').click();
  const connectionResponse = await connection;
  expect(new URL(connectionResponse.url()).searchParams.get('id')).toBe(String(configId));
  expect(await success(connectionResponse)).toBe(true);

  const fileName = `gfx_file_${Date.now().toString(36)}`;
  const encoded = await page.evaluate(text => {
    const canvas = document.createElement('canvas');
    canvas.getContext('2d')!.fillText(text, 5, 20);
    return canvas.toDataURL('image/png').split(',')[1];
  }, fileName);
  const bytes = Buffer.from(encoded, 'base64');
  await navigateByMenu(page, '文件管理', '系统');
  await button(page, '上传文件').click();
  await visibleDialog(page).locator('input[type=file]').setInputFiles({
    name: `${fileName}.png`, mimeType: 'image/png', buffer: bytes,
  });
  await submit(page, 'file/uploadFile');
  await expect(visibleDialog(page)).toBeHidden();
  await page.reload();
  await page.getByPlaceholder('文件名称').fill(fileName);
  const listing = responseFor(page, 'file/page', 'POST',
    record => readField(record.request().postDataJSON(), 'fileName') === fileName);
  await button(page, '查询').click();
  const files = readField(await success(await listing), 'items') as unknown[];
  expect(files).toHaveLength(1);
  expect(String(readField(files[0], 'storageConfigId'))).toBe(String(configId));
  const fileRow = tableRow(page, fileName);
  const preview = responseFor(page, 'file/downloadFile');
  await button(fileRow, '预览').click();
  const previewResponse = await preview;
  expect(previewResponse.ok()).toBe(true);
  expect(previewResponse.request().headers().authorization).toMatch(/^Bearer /);
  expect((await previewResponse.body()).equals(bytes)).toBe(true);
  const image = visibleDialog(page).locator('img');
  await expect(image).toHaveAttribute('src', /^blob:/);
  await expect.poll(() => image.evaluate((element: HTMLImageElement) => element.naturalWidth)).toBeGreaterThan(0);
  await shot(page, 'stored-file-preview');
  await button(visibleDialog(page), '关闭').click();

  const response = responseFor(page, 'file/downloadFile');
  const download = page.waitForEvent('download');
  await button(fileRow, '下载').click();
  expect((await response).ok()).toBe(true);
  const output = testInfo.outputPath('downloaded.png');
  await (await download).saveAs(output);
  expect((await readFile(output)).equals(bytes)).toBe(true);
  await button(fileRow, '删除').click();
  await submit(page, 'file/delete', confirmation(page));
  await expect(fileRow).toHaveCount(0);
});

test('超管上传签名后刷新仍能显示原图', async ({ browser }) => {
  const page = await superadminPage(browser);
  try {
    await page.goto('/');
    await userMenuButton(page).click();
    await page.locator('.p-menu-overlay').getByText('个人中心', { exact: true }).click();
    await expect(page).toHaveURL(/#\/system\/userCenter/);
    const upload = responseFor(page, 'file/uploadSignature');
    await page.locator('.sys-userCenter-container input[type=file][accept=".png"]').setInputFiles('e2e/tests/fixtures/signature-source.png');
    await success(await upload);
    const image = page.locator('.image-signature img');
    await expect.poll(() => image.evaluate((element: HTMLImageElement) => element.naturalWidth)).toBeGreaterThan(0);
    await page.reload();
    await expect.poll(() => image.evaluate((element: HTMLImageElement) => element.naturalWidth)).toBeGreaterThan(0);
    await shot(page, 'superadmin-signature-after-reload');
  } finally {
    await page.context().close();
  }
});

test('验证码开关保存后影响新登录页，关闭后撤下验证码', async ({ browser }) => {
  const page = await superadminPage(browser);
  const loginPage = await anonPage(browser);
  try {
    await page.goto('/');
    const detail = responseFor(page, 'platformCaptchaConfig/detail');
    await navigateByMenu(page, '图形验证码配置', '系统');
    await success(await detail);
    const enabled = page.locator('.platform-captcha-config-container').getByRole('switch').first();
    const initial = await enabled.isChecked();
    const setEnabled = async (value: boolean) => {
      if (await enabled.isChecked() !== value) await enabled.click();
      const response = responseFor(page, 'platformCaptchaConfig/update');
      await button(page, '保存').click();
      const result = await response;
      await success(result);
      expect(readField(result.request().postDataJSON(), 'isEnabled')).toBe(value);
      if (value) await expect(enabled).toBeChecked();
      else await expect(enabled).not.toBeChecked();
    };
    const checkLogin = async (value: boolean) => {
      const config = responseFor(loginPage, 'systemAuth/loginConfig', 'GET');
      const captcha = value ? responseFor(loginPage, 'systemAuth/captcha', 'GET') : undefined;
      if (loginPage.url().includes('#/login')) await loginPage.reload();
      else await loginPage.goto('/#/login');
      expect(readField(await success(await config), 'captchaEnabled')).toBe(value);
      const image = loginPage.locator('.login-code-img img');
      const marker = loginPage.locator('label[for="login-code"] .form-label-required');
      if (captcha) {
        await success(await captcha);
        await expect.poll(() => image.evaluate((element: HTMLImageElement) => element.naturalWidth)).toBeGreaterThan(0);
        await expect(marker).toBeVisible();
      } else {
        await expect(image).toHaveCount(0);
        await expect(marker).toHaveCount(0);
      }
      await shot(loginPage, value ? 'captcha-on-login' : 'captcha-off-login');
    };

    try {
      await setEnabled(true);
      await checkLogin(true);
      await setEnabled(false);
      await checkLogin(false);
    } finally {
      if (await enabled.isChecked() !== initial) await setEnabled(initial);
    }
  } finally {
    await loginPage.context().close();
    await page.context().close();
  }
});

test('文件管理按应用与平台动作分别上传，批量与 Base64 保留各自归属', async ({page, browser}) => {
  const platform = await superadminPage(browser);
  try {
    for (const current of [page, platform]) {
      await current.goto('/');
      await navigateByMenu(current, '文件管理', '系统');
    }
    await expect(button(page, '上传平台文件')).toHaveCount(0);
    const marker = 'catalog_' + Date.now().toString(36);
    for (const [i, action] of ['uploadFileFromBase64', 'uploadFiles', 'platformUploadFile', 'platformUploadFileFromBase64', 'platformUploadFiles'].entries()) {
      const isPlatform = action.startsWith('platform');
      const current = isPlatform ? platform : page;
      const label = ['上传应用 Base64 文件', '批量上传应用文件', '上传平台文件', '上传平台 Base64 文件', '批量上传平台文件'][i];
      await button(current, label).click();
      const count = action.endsWith('Files') ? 2 : 1;
      const files = Array.from({length: count}, (_, index) => {
        const name = marker + '_' + i + '_' + index + '.txt';
        return {name, mimeType: 'text/plain', buffer: Buffer.from(name)};
      });
      await visibleDialog(current).locator('input[type=file]').setInputFiles(files);
      await expect(visibleDialog(current)).toContainText(files[0].name);
      const [response] = await Promise.all([responseFor(current, 'file/' + action), button(visibleDialog(current), '确定').click()]);
      const result = await success(response);
      const rows = Array.isArray(result) ? result : [result];
      expect(rows.map(row => readField(row, 'fileName'))).toEqual(files.map(file => file.name.slice(0, -4)));
      await expect(visibleDialog(current)).toBeHidden();
    }
    await page.getByPlaceholder('文件名称').fill(marker);
    const listing = responseFor(page, 'file/page');
    await button(page, '查询').click();
    expect(readField(await success(await listing), 'total')).toBe(3);
    await expect(page.locator('.p-datatable-tbody tr').filter({hasText: marker})).toHaveCount(3);
    await shot(page, 'catalog-application-uploads');
    await shot(platform, 'catalog-platform-actions');
  } finally {
    await platform.context().close();
  }
});
