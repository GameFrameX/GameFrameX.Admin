import { test as anonymousTest } from './anonymous';
import { waitForApiResponse } from './api-response';
import { readField } from './admin-stack';
import { pageServerSelector, selectServerOption } from './server-selection';
import { createHmac, createHash } from 'node:crypto';
import { expect, test, type BrowserContext, type Page } from '@playwright/test';
import { ADMIN_ROOTS, ADMIN_STATE, expectOverview, navigateByMenu, navigateApplicationAudit, shot, signIn, logoutByMenu, selectTestApplication, currentApplicationRoot } from './helpers';
import { renderedMenuGroups } from './module-coverage';

//  / 集成轮专项断言（第 1 轮 a–g + 第 2 轮 h/i/j）。
// 全部走真实菜单 / 真实表单 / 浏览器内 fetch；每项独立用例并 shot() 留证。

const HUB_API = process.env.E2E_HUB_API_URL;
const CLIENT_API = process.env.E2E_CLIENT_API_URL;

// 独占库通过正式产品接口准备分包，ID 来自该库实际记录，不依赖旧库固定主键。
const FIXTURE_PACKAGE_A = { id: Number(process.env.E2E_PACKAGE_A_ID), label: 'com.e2e.pkg.alpha' };
const FIXTURE_PACKAGE_B = { id: Number(process.env.E2E_PACKAGE_B_ID), label: 'com.e2e.pkg.beta' };

// —— (a) 登录页没有租户字段，admin 与超管都能通过表单登录 ——
anonymousTest('a 登录表单无租户字段且双身份表单登录', async ({ page }) => {
  await page.goto('/#/login');
  await expect(page.locator('#login-account')).toBeVisible();
  await expect(page.locator('#login-password')).toBeVisible();
  // 全表单只有账号与密码两个输入，不存在任何租户/作用域输入或下拉
  expect(await page.locator('input[id], select[id]').count()).toBe(2);
  expect(await page.locator('input[id*="tenant" i], select[id*="tenant" i], input[placeholder*="租户"]').count()).toBe(0);
  await shot(page, 'c406-a-login-form-no-tenant-field');

  // admin 表单登录（种子默认密码经 e2e 环境注入）
  await signIn(page, process.env.E2E_ACCOUNT ?? 'admin', process.env.E2E_PASSWORD ?? '123456');
  await selectTestApplication(page);
  await expectOverview(page);
  await shot(page, 'c406-a-admin-landed');
  await logoutByMenu(page);

  // 超管表单登录（首装密码经 GFX_SUPERADMIN_INITIAL_PASSWORD 注入）
  await signIn(page, process.env.E2E_SUPERADMIN_ACCOUNT ?? 'superadmin',
    process.env.E2E_SUPERADMIN_PASSWORD ?? '123456');
  await selectTestApplication(page);
  await expectOverview(page);
  await shot(page, 'c406-a-superadmin-landed');
});

// —— (c) 改名后的 8 个页面经真实菜单打开、请求改名后的接口、表格渲染 ——
const RENAMED_PAGES = [
  { leaf: '广告回调验签', root: 'C 端交付', urlPart: /#\/application\/\d+\/clientDelivery\/advertisementCallbackConfigEntity/, api: '/api/AdvertisementCallbackConfig/Page' },
  { leaf: '传输签名密钥', root: 'C 端交付', urlPart: /#\/application\/\d+\/clientDelivery\/appSignatureKeyEntity/, api: '/api/AppSignatureKey/Page' },
  { leaf: '渠道定义', root: 'C 端交付', urlPart: /#\/application\/\d+\/clientDelivery\/channelDefinition/, api: '/api/ChannelDefinition/Page' },
  { leaf: 'Client API 策略', root: 'C 端交付', urlPart: /#\/application\/\d+\/clientDelivery\/clientApiPolicyEntity/, api: '/api/ClientApiPolicy/Page' },
  { leaf: '登录票据密钥', root: 'C 端交付', urlPart: /#\/application\/\d+\/clientDelivery\/gameLoginTicketKeyEntity/, api: '/api/GameLoginTicketKey/Page' },
  { leaf: '会话密钥', root: 'C 端交付', urlPart: /#\/application\/\d+\/clientDelivery\/sessionKeyEntity/, api: '/api/SessionKey/Page' },
  { leaf: '对象存储配置', root: '系统', urlPart: /#\/platform\/system\/objectStorageConfigEntity/, api: '/api/ObjectStorageConfig/Page' },
] as const;
// 广告奖励账本为设计内隐藏页（种子 IsHide=true，与玩家订单履约同款先例，侧边栏不露出）——URL 直达验证
const HIDDEN_RENAMED_PAGE = { urlPart: /#\/application\/\d+\/clientDelivery\/gameAdvertisementRewardEntity/, api: '/api/GameAdvertisementReward/Page' };

test('c 改名页面经真实菜单请求改名接口并渲染表格', async ({ page }) => {
  // 所有路由拦截在导航前注册：SPA hash 导航与页面挂载时序不定，后注册可能漏掉首个请求
  const apiHits = new Map<string, boolean>();
  const register = (api: string) => {
    if (apiHits.has(api)) {
      return;
    }
    apiHits.set(api, false);
    void page.route(new RegExp(api.replace(/\//g, '\\/')), async route => {
      if (route.request().method() === 'POST') {
        apiHits.set(api, true);
      }
      await route.continue();
    });
  };
  for (const item of RENAMED_PAGES) {
    register(item.api);
  }
  register(HIDDEN_RENAMED_PAGE.api);

  await page.goto('/');
  await expectOverview(page);
  const applicationRoot = currentApplicationRoot(page);
  for (const item of RENAMED_PAGES) {
    try {
      await navigateByMenu(page, item.leaf, item.root);
    } catch {
      await page.waitForTimeout(1_000);
      await navigateByMenu(page, item.leaf, item.root);
    }
    await expect(page).toHaveURL(item.urlPart);
    await expect(page.locator('.p-datatable')).toBeVisible();
    await expect.poll(() => apiHits.get(item.api) === true, { timeout: 15_000 })
      .toBe(true);
    await shot(page, `c406-c-${item.leaf}`);
    await page.waitForTimeout(300);
  }

  // 隐藏页（广告奖励账本，设计内 IsHide）经 URL 直达：同样请求改名接口并渲染表格
  await page.goto(applicationRoot + '/clientDelivery/gameAdvertisementRewardEntity');
  await expect(page).toHaveURL(HIDDEN_RENAMED_PAGE.urlPart);
  await expect(page.locator('.p-datatable')).toBeVisible();
  await expect.poll(() => apiHits.get(HIDDEN_RENAMED_PAGE.api) === true, { timeout: 15_000 })
    .toBe(true);
  await shot(page, 'c406-c-广告奖励账本-隐藏页直达');
});

// —— (d) 策展页面巡查：记录的页面请求 body/query 不含旧作用域字段；区服请求带 serverId ——
const WALK_LEAVES: Array<{ leaf: string; root?: string }> = [
  { leaf: '运营首页', root: '总览' },
  { leaf: '游戏区服', root: '区服' },
  { leaf: '开服向导', root: '区服' },
  { leaf: '游戏公告', root: '内容运营' },
  { leaf: '活动/功能开关', root: 'C 端交付' },
  { leaf: '远程配置', root: 'C 端交付' },
  { leaf: '在线总览', root: '在线运维' },
  { leaf: '统一审计', root: '在线运维' },
  { leaf: '资产审计', root: '在线运维' },
  { leaf: '游戏用户', root: '玩家' },
  { leaf: '订单', root: '商业化' },
  { leaf: '支付配置', root: 'C 端交付' },
  ...RENAMED_PAGES.map(item => ({ leaf: item.leaf, root: item.root })),
  { leaf: '应用审计', root: '审计' },
];

test('d 全页面请求不含旧作用域字段且区服请求携带 serverId', async ({ page }) => {
  test.setTimeout(300_000);
  const captured: Array<{ url: string; body?: string }> = [];
  page.on('request', request => {
    if (/\/api\//.test(request.url())) {
      captured.push({ url: request.url(), body: request.postData() ?? undefined });
    }
  });

  await page.goto('/');
  await expectOverview(page);

  for (const item of WALK_LEAVES) {
    try {
      await navigateByMenu(page, item.leaf, item.root);
    } catch {
      await page.waitForTimeout(1_000);
      await navigateByMenu(page, item.leaf, item.root);
    }
    if (item.root === '在线运维') {
      const name = process.env.E2E_SERVER_NAME ?? process.env.E2E_MERGE_TARGET_NAME;
      if (!name) throw new Error('必须明确配置当前回归应用内的区服名称');
      await selectServerOption(page, pageServerSelector(page), name);
    }
    await page.waitForTimeout(300);
  }

  expect(captured.length, '应捕获到页面 API 请求').toBeGreaterThan(50);
  const offenders = captured.filter(record =>
    /tenantid|appid|gameappid/i.test(record.url)
    || (record.body !== undefined && /tenantid|appid|gameappid/i.test(record.body)));
  expect(offenders, `旧作用域字段不得出现在任何请求 URL/body：${JSON.stringify(offenders.slice(0, 5))}`).toHaveLength(0);

  // 区服作用域契约：Online 区服维度查询显式携带 serverId（不再有租户/应用字段）
  const scopedRequests = captured.filter(record => /"serverId"\s*:/.test(record.body ?? '') || /serverid=/i.test(record.url));
  test.info().annotations.push({ type: 'c406-d', description: `captured=${captured.length} serverScoped=${scopedRequests.length}` });
  await shot(page, 'c406-d-wire-hygiene');

  expect(scopedRequests.length, '区服作用域查询应携带 serverId').toBeGreaterThan(0);
});

// —— (e) 日志与审计页没有 TenantId 列并且有数据行 ——
const LOG_PAGES = ['操作日志', '访问日志', '差异日志', '异常日志'] as const;

test('e 日志审计页无 TenantId 列且有数据行', async ({ page }) => {
  await page.goto('/');
  await expectOverview(page);
  for (const leaf of LOG_PAGES) {
    await navigateApplicationAudit(page, leaf);
    await expect(page).toHaveURL(/#\/application\/\d+\/audit\//);
    await expect(page.locator('.p-datatable')).toBeVisible();
    const headers = await page.locator('.p-datatable-thead th').allTextContents();
    expect(headers.filter(header => /tenant/i.test(header)), `${leaf} 不得有 TenantId 列`).toHaveLength(0);
    await shot(page, `c406-e-${leaf}`);
  }
  // 数据行：套件此前的真实操作必然产生操作/访问日志（workers=1 顺序执行）
  await navigateApplicationAudit(page, '操作日志');
  await expect(page.locator('.p-datatable-tbody tr').first()).toBeVisible({ timeout: 20_000 });
  const rowCount = await page.locator('.p-datatable-tbody tr').count();
  expect(rowCount, '操作日志应有数据行').toBeGreaterThan(0);
  await navigateApplicationAudit(page, '访问日志');
  await expect(page.locator('.p-datatable-tbody tr').first()).toBeVisible({ timeout: 20_000 });
  await shot(page, 'c406-e-visit-rows');
});

// 同页串联时，前一例的窄屏截图或中途断言失败都不能改变下一例的菜单布局。
function paymentTest(title: string, run: (fixtures: { page: Page; context: BrowserContext }) => Promise<void>) {
  test(title, async ({ page, context }) => {
    const original = page.viewportSize();
    if (!original) throw new Error('支付用例需要可恢复的固定视口');
    try {
      await page.setViewportSize({ width: 1280, height: 720 });
      await run({ page, context });
    } finally {
      await page.setViewportSize(original);
    }
  });
}

// —— (f) 支付配置页回调地址固定为 /{appId}/{packageId}/{action} ——
// 同一笔真实查询在断点两侧复验。弹窗必须完整落在视口中，表格可在自己的容器内滚动。
async function checkPaymentWidths(page: Page, label: string, selector: string) {
  const original = page.viewportSize()!;
  try {
    for (const width of [390, 639, 640, 767, 768, 1023, 1024, 1440]) {
      await page.setViewportSize({ width, height: 960 });
      const surface = page.locator(selector).last();
      await expect(surface).toBeVisible();
      await expect.poll(() => surface.evaluate(element => {
        const box = element.getBoundingClientRect();
        return box.left >= -1 && box.right <= innerWidth + 1 && box.width > 0;
      })).toBe(true);
      if ([390, 768, 1440].includes(width)) await shot(page, label + '-' + width);
    }
  } finally {
    await page.setViewportSize(original);
  }
}

paymentTest('f 支付配置回调地址为应用和分包固定路径', async ({ page, context }) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write'], { origin: new URL(process.env.E2E_APP_URL ?? 'http://127.0.0.1:21140').origin });
  await page.goto('/');
  await expectOverview(page);
  const packageName = FIXTURE_PACKAGE_A.id ? FIXTURE_PACKAGE_A.label : `com.e2e.c424.p${Date.now()}`;
  if (!FIXTURE_PACKAGE_A.id) {
    await navigateByMenu(page, '分包管理', 'C 端交付');
    await page.locator('.p-datatable-tbody tr').first().waitFor();
    if (!await page.getByText(packageName, { exact: true }).count()) {
      await page.getByRole('button', { name: '新增' }).first().click();
      const dialog = page.locator('.p-dialog:visible').first();
      const inputs = dialog.locator('input[type="text"]:visible');
      await inputs.nth(0).fill(packageName);
      await inputs.nth(1).fill('C424 Alpha');
      await inputs.nth(2).fill('1.0');
      await dialog.getByRole('button', { name: '确定' }).click();
      await expect(dialog).toBeHidden();
      await expect(page.getByText(packageName, { exact: true }).first()).toBeVisible();
    }
  }
  const loaded = waitForApiResponse(page, 'GamePaymentConfig/Page', 'POST', response => response.ok());
  await navigateByMenu(page, '支付配置', 'C 端交付');
  await expect(page).toHaveURL(/#\/application\/\d+\/clientDelivery\/gamePaymentConfigEntity/);
  await expect(page.locator('.p-datatable')).toBeVisible();
  await loaded;
  await page.locator('.payment-scope-pkg').click();
  await page.getByRole('option', { name: packageName }).click();

  // 新装库无支付配置行：经真实 UI 新增一条（渠道字段由 schema 默认值自动填充）
  await page.getByRole('button', { name: '新增' }).first().click();
  const paymentDialog = page.locator('.p-dialog:visible').first();
  await expect(paymentDialog).toBeVisible();
  await expect(paymentDialog).toContainText(packageName);
  await paymentDialog.getByRole('combobox').nth(1).click();
  const channelOption = page.locator('.p-select-option:visible').first();
  await channelOption.waitFor({ state: 'visible', timeout: 8_000 });
  await channelOption.click();
  await page.waitForTimeout(800);
  // 渠道 schema 的必填字段（各渠道不同）逐个补齐，否则表单校验拦截提交
  const requiredInputs = paymentDialog.locator('input[type="text"]:visible, textarea:visible');
  const requiredCount = await requiredInputs.count();
  for (let index = 0; index < requiredCount; index += 1) {
    const input = requiredInputs.nth(index);
    if (!(await input.inputValue())) {
      await input.fill('E2E_PAYMENT_FIXTURE');
    }
  }
  await page.waitForTimeout(300);
  await shot(page, 'c424-payment-dialog');
  await checkPaymentWidths(page, 'c424-payment-dialog', '.p-dialog:visible');
  const created = waitForApiResponse(page, 'GamePaymentConfig/Add', 'POST', response => response.ok());
  await page.locator('.p-dialog-footer button', { hasText: '确定' }).first().click();
  await expect(paymentDialog).toBeHidden({ timeout: 20_000 });
  await expect(page.locator('.p-datatable-tbody tr:not(:has-text("暂无数据"))').first()).toBeVisible({ timeout: 20_000 });

  const row = (await (await created).json()).data;
  expect(readField(row, 'currentVersionId')).toBeTruthy();
  await expect(page.locator('.p-datatable-tbody')).toContainText(packageName);
  await page.locator('.p-datatable-tbody tr').first().getByText('复制回调地址', { exact: true }).locator('..').click();
  await expect(page.locator('.p-toast')).toBeVisible();
  const notifyUrl = await page.evaluate(() => navigator.clipboard.readText());
  expect(notifyUrl, `回调地址应为应用和分包固定路径：${notifyUrl}`).toMatch(/^\/[1-9]\d*\/[1-9]\d*\/notify\w+$/);
  expect(notifyUrl.startsWith(`/${readField(row, 'applicationId')}/${readField(row, 'packageId')}/`)).toBe(true);
  expect(notifyUrl.match(/\/\d+\/\d+\/\d+(\/|$)/), '不得出现旧三段数字路径').toBeNull();
  await shot(page, 'c424-payment-notify');
  await page.getByRole('button', {name: '应用支付配置汇总'}).click();
  const matrix = page.locator('.payment-matrix');
  const prod = matrix.locator('tbody tr').filter({hasText: packageName}).filter({hasText: 'Prod'});
  await expect(prod).toContainText('已配置');
  await expect(matrix.locator('tbody tr').filter({hasText: packageName}).filter({hasText: 'Sandbox'})).toContainText('缺失');
  if (process.env.E2E_C424_MATRIX_FIXTURES) {
    for (const [name, text] of [
      ['c424.master', '已配置'], ['c424.child', '继承自 c424.master'], ['c424.disabled', '已关闭'],
      ['c424.conflict', '冲突'], ['c424.blocked', '母包已关闭'],
    ] as const) {
      const row = matrix.locator('tbody tr').filter({ has: page.getByText(name, { exact: true }) }).filter({ hasText: 'Prod' });
      await expect(row).toContainText(text);
    }
  }
  await shot(page, 'c424-payment-matrix');
  await checkPaymentWidths(page, 'c424-payment-matrix', '.payment-matrix');
  await page.keyboard.press('Escape');
  await expect(matrix).toBeHidden();
  const detail = waitForApiResponse(page, 'GamePaymentConfig/Detail', 'GET', response => response.ok());
  await page.locator('.p-datatable-tbody tr').first().getByText('编辑', {exact: true}).click();
  const metadata = (await (await detail).json()).data;
  expect(readField(metadata, 'configJson')).toMatch(/^\*+$/);
  await expect(paymentDialog).toContainText('V1');
  await expect(paymentDialog.getByRole('combobox').first()).toBeDisabled();
  await shot(page, 'c424-payment-version');
  await paymentDialog.getByRole('button', { name: '取消' }).click();

  // 清理：删除新增行，保持库内无测试残留
  await page.locator('.p-datatable-tbody tr').first().getByText('删除', { exact: true }).locator('..').click();
  await page.locator('.p-confirmdialog-accept-button, .p-dialog-footer button', { hasText: '确定' }).last().click();
  await expect(page.locator('.p-datatable-tbody')).not.toContainText(packageName);

  if (process.env.E2E_C424_PLAYER_FIXTURES) {
    await page.getByRole('button', { name: '新增' }).first().click();
    await paymentDialog.getByRole('combobox').nth(1).click();
    const schema = waitForApiResponse(page, 'GamePaymentConfig/Schema', 'GET', response => response.ok());
    await page.getByRole('option', { name: '微信小游戏', exact: true }).click();
    const schemaFields = readField((await (await schema).json()).data, 'fields');
    expect(Array.isArray(schemaFields)).toBe(true);
    expect((schemaFields as unknown[]).map(field => readField(field, 'key'))).toEqual([
      'AppId', 'AppSecret', 'OfferId', 'ZoneId', 'AppKey', 'Platform',
      'MessagePushToken', 'MessagePushEncodingAesKey', 'EnableOrderLookup',
    ]);
    await expect(paymentDialog.locator('.payment-field')).toHaveCount(9);
    await expect(paymentDialog.locator('.payment-field .p-toggleswitch')).toHaveCount(1);
    await expect(paymentDialog).toContainText('EnableOrderLookup');
    const secrets = paymentDialog.locator('input[type="password"]:visible');
    await expect(secrets).toHaveCount(4);
    const submit = paymentDialog.getByRole('button', { name: '确定' });
    await submit.click();
    await expect(page.getByText('AppId不能为空', { exact: true })).toBeVisible();
    const fillMini = async (suffix: string) => {
      const fields = paymentDialog.locator('.payment-field input[type="text"]:visible, .payment-field input[type="password"]:visible');
      const values = ['wx-c424', 'test-secret', 'offer-' + suffix, '1', 'test-key-' + suffix, 'android', 'test-token', 'a'.repeat(43)];
      await expect(fields).toHaveCount(values.length);
      for (const [index, value] of values.entries()) await fields.nth(index).fill(value);
    };
    await fillMini('one');
    await paymentDialog.getByText('EnableOrderLookup').scrollIntoViewIfNeeded();
    await shot(page, 'c424-mini-credentials');
    const saved = waitForApiResponse(page, 'GamePaymentConfig/Add', 'POST', response => response.ok());
    await submit.click();
    expect(JSON.stringify(await (await saved).json())).not.toContain('test-secret');
    await expect(paymentDialog).toBeHidden();
    const miniRow = page.locator('.p-datatable-tbody tr').filter({ hasText: '微信小游戏' });
    const themeSwitch = page.getByRole('button', { name: '深色模式' });
    await themeSwitch.click();
    await miniRow.getByText('编辑', { exact: true }).click();
    await expect(paymentDialog).toContainText('V1');
    await expect(secrets.first()).toHaveValue('');
    await expect(paymentDialog.locator('.payment-field .p-toggleswitch')).toHaveCount(1);
    await paymentDialog.getByText('EnableOrderLookup').scrollIntoViewIfNeeded();
    await shot(page, 'c424-mini-edit-theme');
    await fillMini('two');
    const updated = waitForApiResponse(page, 'GamePaymentConfig/Update', 'POST', response => response.ok());
    await submit.click();
    await updated;
    await expect(paymentDialog).toBeHidden();
    await themeSwitch.click();
    await miniRow.getByText('编辑', { exact: true }).click();
    await expect(paymentDialog).toContainText('V2');
    await expect(paymentDialog).toContainText('已替换');
    await shot(page, 'c424-mini-rotation');
    await paymentDialog.getByRole('button', { name: '取消' }).click();
    await miniRow.getByText('删除', { exact: true }).click();
    await page.locator('.p-confirmdialog-accept-button, .p-dialog-footer button', { hasText: '确定' }).last().click();
    await expect(miniRow).toHaveCount(0);
  }
});

// —— (g) Hub 机器通道：真实页面建凭证，HMAC 正确 200 / 篡改与缺失被拒 / 旧租户头无影响 ——
function hmacSignature(secret: string, method: string, path: string, query: string, keyId: string, ts: number, nonce: string, body: string): string {
  const bodyHash = createHash('sha256').update(body, 'utf8').digest('hex');
  const message = ['v2', method, path, query, keyId, String(ts), nonce, bodyHash].join('\n');
  return createHmac('sha256', secret).update(message, 'utf8').digest('base64');
}

async function hubSync(page: Page, headers: Record<string, string>): Promise<{ status: number; code: number | null }> {
  return page.evaluate(async ({ endpoint, requestHeaders }) => {
    const body = JSON.stringify({});
    const response = await fetch(endpoint, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', ...requestHeaders },
      body,
    });
    let code: number | null = null;
    try {
      const envelope = await response.json();
      code = typeof envelope.code === 'number' ? envelope.code : null;
    } catch {
      // 401/403 的错误体不总是 JSON
    }
    return { status: response.status, code };
  }, { endpoint: `${HUB_API}/api/FeatureSwitchSync/Sync`, requestHeaders: headers });
}

test('g Hub 机器通道 HMAC 鉴权与旧租户头被忽略', async ({ page }) => {
  if (!HUB_API) {
    throw new Error('缺少 E2E_HUB_API_URL（隔离 Hub.Api 地址）');
  }

  // 真实页面创建凭证（绑定 admin、scope=FeatureSwitchSync）
  await page.goto('/');
  await expectOverview(page);
  await navigateByMenu(page, '应用开放访问凭证', 'C 端交付');
  await expect(page.locator('.p-datatable')).toBeVisible();
  await page.getByRole('button', { name: '新增' }).first().click();
  await expect(page.locator('.p-dialog')).toBeVisible();
  await page.locator('.p-dialog input[placeholder="请输入责任场景编码"]').fill('c406-e2e');
  await page.locator('.p-dialog input[placeholder="请输入责任主体"]').fill('集成轮回归');
  await page.locator('.p-dialog textarea[placeholder="请输入使用目的"]').fill('C406 集成轮机器通道验证');
  await page.locator('.p-dialog .p-select').first().click();
  // 绑定用户选项文本为「账号(真实姓名)」；真实姓名随引导账号不同（新装为「初始业务管理员」），按账号前缀匹配
  await page.locator('.p-select-option', { hasText: `${process.env.E2E_ACCOUNT ?? 'admin'}(` }).first().click();
  await page.locator('.p-dialog .p-multiselect').first().click();
  await page.locator('.p-multiselect-option', { hasText: 'FeatureSwitchSync' }).first().click();
  await page.keyboard.press('Escape');
  await page.screenshot({ path: test.info().outputPath('c406-g-credential-dialog.png') });
  await page.locator('.p-dialog-footer button', { hasText: '确定' }).first().click();

  // 一次性密钥展示框：读取 AccessKey/AccessSecret（截图只拍凭证列表，不拍密文明文）
  const secretDialog = page.locator('.p-dialog').last();
  await expect(secretDialog).toBeVisible({ timeout: 20_000 });
  const accessKey = (await secretDialog.locator('code').first().textContent() ?? '').trim();
  const accessSecret = (await secretDialog.locator('code').nth(1).textContent() ?? '').trim();
  expect(accessKey.length, '应取得 AccessKey').toBeGreaterThan(10);
  expect(accessSecret.length, '应取得 AccessSecret').toBeGreaterThan(20);
  await secretDialog.getByRole('button').last().click();
  await shot(page, 'c406-g-credential-created');

  // 1. HMAC 正确 → 200 + 业务码 0
  const ts = Math.floor(Date.now() / 1000);
  const nonce = `c406-${ts}-${Math.random().toString(36).slice(2, 8)}`;
  const goodSig = hmacSignature(accessSecret, 'POST', '/api/FeatureSwitchSync/Sync', '', accessKey, ts, nonce, JSON.stringify({}));
  const accepted = await hubSync(page, { Signature: `v2;${accessKey};${ts};${nonce};${goodSig}` });
  expect(accepted.status, '正确 HMAC 签名必须 200').toBe(200);
  expect(accepted.code, '业务信封码应为 0').toBe(0);

  // 2. 无签名头 → 401
  const unsigned = await hubSync(page, {});
  expect(unsigned.status, '缺失签名头必须被拒绝').toBe(401);

  // 3. 签名被篡改 → 401
  const tampered = await hubSync(page, { Signature: `v2;${accessKey};${ts};${nonce};${goodSig.slice(0, -4)}AAAA` });
  expect(tampered.status, '篡改签名必须被拒绝').toBe(401);

  // 4. 正确签名 + 旧三个租户/应用头 → 结果与不带完全一致（旧头被忽略）
  const ts2 = ts + 1;
  const nonce2 = `c406-${ts2}-x`;
  const sig2 = hmacSignature(accessSecret, 'POST', '/api/FeatureSwitchSync/Sync', '', accessKey, ts2, nonce2, JSON.stringify({}));
  const withLegacy = await hubSync(page, {
    Signature: `v2;${accessKey};${ts2};${nonce2};${sig2}`,
    'GameFrameX-Tenant-Id': '1300000000001',
    'GameFrameX-App-Id': '1081001',
    'GameFrameX-App-Secret': 'legacy-secret-not-read',
  });
  expect(withLegacy.status, '附带旧租户/应用头不得改变结果').toBe(accepted.status);
  expect(withLegacy.code, '附带旧租户/应用头不得改变业务码').toBe(accepted.code);
});

// 引导仅建立平台身份，业务根集合须经正式成员授权和显式选择验证。
anonymousTest('h 显式授权业务管理员选择应用后九根齐全', async ({ page }) => {
  // setup 通过应用成员页面显式授予本应用管理员模板，不依赖 seed 默认应用。
  await signIn(page, process.env.E2E_ACCOUNT ?? 'admin', process.env.E2E_PASSWORD ?? '123456');
  await selectTestApplication(page);
  await expectOverview(page);
  expect((await renderedMenuGroups(page)).map(group => group.group)).toEqual([...ADMIN_ROOTS]);
  await shot(page, 'c406-h-bootstrap-admin-first-login-nine-roots');
  await page.context().storageState({ path: ADMIN_STATE });
});

// 清理夹具分包上遗留的广告回调配置（历史失败运行的残留），保证唯一约束可重跑
async function deleteExistingAdConfigs(page: Page, packagePrefixes: string[]): Promise<void> {
  for (const prefix of packagePrefixes) {
    for (let guard = 0; guard < 5; guard += 1) {
      const row = page.locator('.p-datatable-tbody tr').filter({ hasText: prefix }).first();
      if (await row.count() === 0) {
        break;
      }
      await row.getByText('删除', { exact: true }).click();
      await page.locator('role=button[name="确定"]').first().click();
      await page.waitForTimeout(500);
    }
  }
}

// —— (i) 广告回调配置：真实界面选分包新增、编辑回显；回调地址固定为 /{appId}/{packageId}/{action} ——
test('i 广告回调配置分包选择回显且回调地址应用和分包固定路径', async ({ page, request }) => {
  if (!CLIENT_API) {
    throw new Error('缺少 E2E_CLIENT_API_URL（隔离 Client.Api 地址）');
  }
  const token = `GFX_E2E_ADCI_${Date.now().toString(36)}`;

  await page.goto('/');
  await expectOverview(page);
  await navigateByMenu(page, '广告回调验签', 'C 端交付');
  await expect(page.locator('.p-datatable-tbody')).toBeVisible({ timeout: 20_000 });
  // 前置清理：失败重跑可能留下夹具分包上的配置，(PackageId, Provider) 唯一会令新增被拒
  await deleteExistingAdConfigs(page, [FIXTURE_PACKAGE_A.label, FIXTURE_PACKAGE_B.label]);

  // 新增：真实界面选择分包（分包是配置身份的一部分）
  await page.locator('role=button[name="新增"]').first().click();
  const dialog = page.locator('.p-dialog');
  await expect(dialog).toBeVisible({ timeout: 10_000 });
  await expect(dialog.locator('.parameter-panel')).toBeVisible({ timeout: 10_000 });
  await dialog.locator('role=combobox >> nth=1').click();
  const optionA = page.locator('role=option', { hasText: FIXTURE_PACKAGE_A.label }).first();
  await optionA.waitFor({ state: 'visible', timeout: 8_000 });
  await optionA.click();
  const chosenLabel = (await dialog.locator('role=combobox >> nth=1').evaluate((el) => {
    return (el.closest('.p-select')?.querySelector('.p-select-label')?.textContent ?? '').trim();
  }));
  expect(chosenLabel, '分包选择器未回显所选标签').toContain(FIXTURE_PACKAGE_A.label);
  await dialog.locator('role=textbox >> nth=0').fill(`https://cb.example.test/${token}`);
  await dialog.locator('.p-password input').first().fill('E2eAdSecret-Alpha-001');
  await shot(page, 'c406-i-adconfig-package-selected');
  await dialog.locator('role=button[name="确定"]').first().click();
  await expect(page.locator('.p-datatable-tbody')).toContainText(token, { timeout: 20_000 });

  // 编辑回显：分包标签与新增时一致
  await page.locator(`tr:has-text("${token}") >> text=编辑`).first().click();
  await expect(dialog).toBeVisible({ timeout: 10_000 });
  await expect(dialog.locator('.parameter-panel')).toBeVisible({ timeout: 10_000 });
  const echoedLabel = (await dialog.locator('role=combobox >> nth=1').evaluate((el) => {
    return (el.closest('.p-select')?.querySelector('.p-select-label')?.textContent ?? '').trim();
  }));
  expect(echoedLabel, '编辑弹窗必须回显新增时所选分包').toContain(FIXTURE_PACKAGE_A.label);
  await shot(page, 'c406-i-adconfig-edit-echo-package');
  await dialog.locator('role=button[name="确定"]').first().click();
  await page.waitForTimeout(600);

  // 回调地址固定为 /{appId}/{packageId}/{action}：带分包段命中端点（非 404，验签拒绝为 601），
  // 缺分包段直接 404——不存在旧的多段路由形态。
  const withPackage = await request.get(`${CLIENT_API}/api/GameAdWebHook/TopOnNotify/${FIXTURE_PACKAGE_A.id}`);
  expect(withPackage.status(), '带 packageId 的回调地址必须命中端点').toBe(601);
  // 缺分包段直接 404：请求走到路由层验证「缺 packageId 段 → 404」。
  const withoutPackage = await request.get(`${CLIENT_API}/api/GameAdWebHook/TopOnNotify`);
  expect(withoutPackage.status(), '缺 packageId 的回调地址必须 404').toBe(404);
  await shot(page, 'c406-i-adconfig-callback-url-form');

  // 清理本轮配置（保持 (PackageId, Provider) 可被后续用例复用）
  await page.locator(`tr:has-text("${token}") >> text=删除`).first().click();
  await page.locator('role=button[name="确定"]').first().click();
  await expect(page.locator('.p-datatable-tbody')).not.toContainText(token, { timeout: 20_000 });
});

// —— (j) 接口级补充证据：同 provider 双分包不同密钥，跨包密钥被拒；缺 packageId 404 ——
function topOnSign(secret: string, transId: string): string {
  const raw = `trans_id=${transId}&placement_id=p-1&adsource_id=a-1&reward_amount=10&reward_name=coin&sec_key=${secret}`;
  return createHash('md5').update(raw, 'utf8').digest('hex');
}

function topOnCallbackUrl(packageId: number, secret: string, transId: string): string {
  const query = new URLSearchParams({
    trans_id: transId,
    placement_id: 'p-1',
    adsource_id: 'a-1',
    reward_amount: '10',
    reward_name: 'coin',
    user_id: '9200000000201',
    is_test: '0',
    sign: topOnSign(secret, transId),
  });
  return `${CLIENT_API}/api/GameAdWebHook/TopOnNotify/${packageId}?${query.toString()}`;
}

test('j 广告回调跨包密钥被拒且缺分包 404', async ({ page, request }) => {
  if (!CLIENT_API) {
    throw new Error('缺少 E2E_CLIENT_API_URL（隔离 Client.Api 地址）');
  }
  const tokenAlpha = `GFX_E2E_ADCJ_A_${Date.now().toString(36)}`;
  const tokenBeta = `GFX_E2E_ADCJ_B_${Date.now().toString(36)}`;
  const secretAlpha = 'E2eAdSecret-Alpha-101';
  const secretBeta = 'E2eAdSecret-Beta-202';

  await page.goto('/');
  await expectOverview(page);
  await navigateByMenu(page, '广告回调验签', 'C 端交付');
  await expect(page.locator('.p-datatable-tbody')).toBeVisible({ timeout: 20_000 });
  await deleteExistingAdConfigs(page, [FIXTURE_PACKAGE_A.label, FIXTURE_PACKAGE_B.label]);

  // 同一 provider（TopOn）下两个分包各配一条不同密钥的配置（真实界面）
  for (const [fixture, urlToken, secret] of [
    [FIXTURE_PACKAGE_A, tokenAlpha, secretAlpha],
    [FIXTURE_PACKAGE_B, tokenBeta, secretBeta],
  ] as const) {
    await page.locator('role=button[name="新增"]').first().click();
    const dialog = page.locator('.p-dialog');
    await expect(dialog).toBeVisible({ timeout: 10_000 });
    await expect(dialog.locator('.parameter-panel')).toBeVisible({ timeout: 10_000 });
    await dialog.locator('role=combobox >> nth=1').click();
    const option = page.locator('role=option', { hasText: fixture.label }).first();
    await option.waitFor({ state: 'visible', timeout: 8_000 });
    await option.click();
    await dialog.locator('role=textbox >> nth=0').fill(`https://cb.example.test/${urlToken}`);
    await dialog.locator('.p-password input').first().fill(secret);
    await dialog.locator('role=button[name="确定"]').first().click();
    await expect(page.locator('.p-datatable-tbody')).toContainText(urlToken, { timeout: 20_000 });
  }
  await shot(page, 'c406-j-two-package-configs');

  // 1. A 包回调用 B 包密钥签名 → 601 拒绝（配置按『分包 + provider』精确命中）
  const crossKey = await request.get(topOnCallbackUrl(FIXTURE_PACKAGE_A.id, secretBeta, 'TX-CROSS-KEY'));
  expect(crossKey.status(), '跨包密钥签名必须被拒绝（601）').toBe(601);

  // 2. A 包回调用 A 包自身密钥签名 → 非 601（签名被接受；业务后续校验失败属预期，无角色夹具）
  const ownKey = await request.get(topOnCallbackUrl(FIXTURE_PACKAGE_A.id, secretAlpha, 'TX-OWN-KEY'));
  expect(ownKey.status(), '本包密钥签名应通过验签（结果不应再是 601）').not.toBe(601);

  // 3. 缺 packageId → 404（路由必填，唯一 URL 形态）
  const missingPackage = await request.get(`${CLIENT_API}/api/GameAdWebHook/TopOnNotify?trans_id=tx`);
  expect(missingPackage.status(), '缺 packageId 必须返回 404').toBe(404);

  // 清理两条配置
  for (const urlToken of [tokenAlpha, tokenBeta]) {
    await page.locator(`tr:has-text("${urlToken}") >> text=删除`).first().click();
    await page.locator('role=button[name="确定"]').first().click();
    await expect(page.locator('.p-datatable-tbody')).not.toContainText(urlToken, { timeout: 20_000 });
  }
});

paymentTest('C424 玩家订单按来源分包汇总，在明暗主题保留数字对齐', async ({ page }) => {
  await page.goto('/');
  await expectOverview(page);
  const pending = waitForApiResponse(page, 'GamePlayerOrder/Summary', 'POST', response => response.ok());
  await navigateByMenu(page, '玩家订单', '商业化');
  const summary = (await (await pending).json()).data;
  const rows = readField(summary, 'packageBreakdown') as unknown[];
  expect(Array.isArray(rows)).toBe(true);
  const table = page.locator('.package-breakdown');
  await expect(table).toBeVisible();
  await expect(table.locator('th')).toHaveCount(3);
  for (const column of await table.locator('th').all()) await expect(column).toHaveCSS('text-align', 'right');
  for (const row of rows) {
    const id = String(readField(row, 'sourcePackageId'));
    const record = table.locator('tbody tr').filter({hasText: id});
    await expect(record.locator('td')).toHaveText([id, String(readField(row, 'amount')), String(readField(row, 'count'))]);
    for (const cell of await record.locator('td').all()) await expect(cell).toHaveCSS('text-align', 'right');
  }
  const effective = page.locator('.effective-package-breakdown');
  await expect(effective).toBeVisible();
  for (const row of readField(summary, 'effectivePackageBreakdown') as unknown[]) {
    const id = String(readField(row, 'effectivePackageId'));
    await expect(effective.locator('tbody tr').filter({hasText: id}).locator('td')).toHaveText([id, String(readField(row, 'amount')), String(readField(row, 'count'))]);
  }
  await shot(page, 'c424-package-summary');
  await checkPaymentWidths(page, 'c424-package-summary', '.effective-package-breakdown');
  await page.locator('role=button[name="深色模式"]').click();
  await expect(page.locator('html')).toHaveClass(/dark/);
  await page.setViewportSize({ width: 768, height: 960 });
  await expect(table).toBeVisible();
  await shot(page, 'c424-package-summary-dark');
  await checkPaymentWidths(page, 'c424-package-summary-dark', '.effective-package-breakdown');
});

paymentTest('C424 窄屏从抽屉菜单进入玩家订单', async ({ page }) => {
  await page.goto('/');
  await expectOverview(page);
  await page.setViewportSize({ width: 768, height: 960 });
  const toggle = page.locator('.layout-header .collapse-btn');
  await expect(toggle).toHaveAttribute('aria-expanded', 'false');
  await toggle.click();
  const drawer = page.locator('.mobile-menu-drawer');
  await expect(drawer).toBeVisible();
  await shot(page, 'c424-menu-768');
  const pending = waitForApiResponse(page, 'GamePlayerOrder/Page', 'POST', response => response.ok());
  await navigateByMenu(page, '玩家订单', '商业化');
  const orders = page.locator('.gamePlayerOrder-container');
  const result = await (await pending).json();
  expect(result.code).toBe(0);
  await expect(drawer).toBeHidden();
  await expect(orders).toBeVisible();
  const rows = readField(result.data, 'items') as unknown[];
  if (rows.length) await expect(orders.locator('.p-datatable-tbody tr').first()).toBeVisible();
  else await expect(orders.locator('.crud-data-table-empty')).toBeVisible();
  await shot(page, 'c424-orders-768');
});

paymentTest('C424 游戏角色沙盒标记与原订单提示', async ({ page }) => {
  test.skip(!process.env.E2E_C424_PLAYER_FIXTURES, '需同一区服两个角色 C424-visible 和 C424-release，分别为沙盒与正式');
  await page.goto('/');
  await expectOverview(page);
  const pending = waitForApiResponse(page, 'GamePlayer/Page', 'POST', response => response.ok());
  await navigateByMenu(page, '游戏角色', '玩家');
  const result = (await (await pending).json()).data;
  const items = readField(result, 'items') as unknown[];
  for (const [name, sandbox] of [['C424-visible', true], ['C424-release', false]] as const) {
    expect(readField(items.find(i => readField(i, 'name') === name), 'isSandbox')).toBe(sandbox);
    const row = page.locator('.p-datatable-tbody tr').filter({ hasText: name });
    await expect(row).toBeVisible();
    await row.getByText(sandbox ? '设置为非沙盒用户' : '设置为沙盒用户', { exact: true }).click();
    const dialog = page.locator('.p-dialog:visible').last();
    await expect(dialog).toContainText('仅影响新订单，已有订单的支付环境不变');
    await shot(page, name);
    await checkPaymentWidths(page, name, '.p-dialog:visible');
    await dialog.getByRole('button', { name: '取消' }).click();
  }
  const player = items.find(item => readField(item, 'name') === 'C424-visible');
  const playerId = String(readField(player, 'playerId'));
  expect(playerId).toMatch(/^[1-9][0-9]*$/);
  expect(readField(player, 'roleId')).toBeUndefined();
  const view = page.locator('.gamePlayerEntity-container');
  await view.getByPlaceholder('请输入角色ID').fill(playerId);
  const filtered = waitForApiResponse(page, 'GamePlayer/Page', 'POST', response => response.ok());
  await view.getByRole('button', { name: '查询', exact: true }).click();
  const response = await filtered;
  expect(String(readField(response.request().postDataJSON(), 'playerId'))).toBe(playerId);
  const rows = view.locator('.p-datatable-tbody tr');
  await expect(rows).toHaveCount(1);
  await expect(rows).toContainText(playerId);
  await expect(rows).toContainText('C424-visible');
  await shot(page, 'player-identifier-filter');
  await page.getByRole('button', { name: '深色模式' }).click();
  await expect(page.locator('html')).toHaveClass(/dark/);
  await page.setViewportSize({ width: 768, height: 960 });
  await expect(rows).toContainText(playerId);
  await shot(page, 'player-identifier-filter-dark');
});

paymentTest('玩家订单和玩家订单履约只展示允许的写入入口', async ({ page }) => {
  await page.goto('/');
  await expectOverview(page);
  const orders = waitForApiResponse(page, 'GamePlayerOrder/Page');
  await navigateByMenu(page, '玩家订单', '商业化');
  expect((await (await orders).json()).code).toBe(0);
  const orderPage = page.locator('.gamePlayerOrder-container');
  await expect(orderPage).toBeVisible();
  await expect(orderPage.getByRole('button', { name: /新增|创建订单/ })).toHaveCount(0);

  const ledger = waitForApiResponse(page, 'GamePlayerOrderFulfillment/Page');
  await page.getByRole('link', { name: '玩家订单履约', exact: true }).click();
  const result = await (await ledger).json();
  expect(result.code).toBe(0);
  const items = readField(result.data, 'items') as unknown[];
  const ledgerPage = page.locator('.gamePlayerOrderFulfillment-container');
  await expect(ledgerPage).toBeVisible();
  await expect(ledgerPage.locator(items.length ? '.p-datatable-tbody tr' : '.crud-data-table-empty').first()).toBeVisible();
  await expect(ledgerPage.getByRole('button', { name: /新增|修改|编辑|删除/ })).toHaveCount(0);
  await shot(page, 'order-fulfillment-read-only');
});

paymentTest('C424 权益发货仅重试耗尽后允许重发，未知只核对', async ({ page }) => {
  test.skip(!process.env.E2E_C424_MATRIX_FIXTURES, '需隔离订单和发货账本夹具');
  await page.goto('/');
  await expectOverview(page);
  await navigateByMenu(page, '玩家订单', '商业化');
  const pending = waitForApiResponse(page, 'GamePlayerOrderFulfillment/Page');
  await page.getByRole('link', { name: '玩家订单履约', exact: true }).click();
  const listed = await pending;
  expect(listed.status(), listed.request().postData() ?? '').toBe(200);
  const items = readField((await listed.json()).data, 'items') as unknown[];
  for (const id of ['42431', '42432', '42433']) {
    const item = items.find(r => String(readField(r, 'orderId')) === id);
    // 统一账本：投递次数随行暴露；待人工的行可重发，待核对的行只核对。
    expect(typeof readField(item, 'attemptCount')).toBe('number');
    if (id === '42432') expect(readField(item, 'status')).toBe(8);
    if (id === '42433') expect(readField(item, 'status')).toBe(5);
    const row = page.getByRole('row').filter({ hasText: id });
    await expect(row).toBeVisible();
    await expect(row.getByRole('button', {name: '重发', exact: true})).toHaveCount(id === '42432' ? 1 : 0);
    await expect(row.getByRole('button', {name: '核对状态', exact: true})).toHaveCount(id === '42433' ? 1 : 0);
    await expect(row.getByRole('button', {name: '补偿', exact: true})).toHaveCount(0);
  }
  await shot(page, 'c424-delivery-permissions');
  await page.getByRole('row').filter({ hasText: '42432' }).getByRole('button', {name: '重发', exact: true}).click();
  const dialog = page.getByRole('dialog', {name: '重发发货'});
  await expect(dialog.locator('textarea')).toBeVisible();
  await shot(page, 'c424-delivery-confirm');
  await checkPaymentWidths(page, 'c424-delivery-confirm', '.p-dialog:visible');
  await dialog.getByRole('button', {name: '取消'}).click();
});

paymentTest('C424 分包整包继承须确认删除自有配置，取消不写入', async ({ page }) => {
  test.skip(!process.env.E2E_C424_MATRIX_FIXTURES, '需隔离母包和冲突子包');
  await page.goto('/');
  await expectOverview(page);
  const loaded = waitForApiResponse(page, 'GameAppPackage/Page', 'POST', response => response.ok());
  await navigateByMenu(page, '分包管理', 'C 端交付');
  await loaded;
  await page.getByRole('textbox', { name: '包名', exact: true }).fill('c424.conflict');
  await page.getByRole('button', { name: '查询', exact: true }).click();
  let writes = 0;
  page.on('request', r => { if (r.url().includes('/GameAppPackage/Update')) writes++; });
  const row = page.locator('.p-datatable-tbody tr').filter({ hasText: 'c424.conflict' });
  await row.getByText('编辑', { exact: true }).click();
  const dialog = page.locator('.p-dialog:visible').first();
  const mode = dialog.getByRole('combobox', { name: '支付模式' });
  await mode.click();
  await expect(page.getByRole('option')).toHaveCount(3);
  await shot(page, 'c424-package-modes');
  await page.keyboard.press('Escape');
  await dialog.getByText('改为继承并删除自有支付配置').click();
  await dialog.getByRole('button', { name: '确定' }).click();
  const confirm = page.getByRole('alertdialog', { name: '确认删除自有支付配置' });
  await expect(confirm).toContainText('全部渠道、全部环境');
  await shot(page, 'c424-package-confirm');
  await checkPaymentWidths(page, 'c424-package-confirm', '[role="alertdialog"]:visible');
  await confirm.getByRole('button', { name: '取消' }).click();
  await expect(confirm).toBeHidden();
  await expect(dialog).toBeVisible();
  expect(writes).toBe(0);
});

paymentTest('C424 切换应用丢弃玩家订单迟到响应', async ({ page }) => {
  const second = process.env.E2E_C424_EMPTY_APPLICATION;
  test.skip(!second, '需显式授权的第二个空应用与非空订单夹具');
  const errors: string[] = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.goto('/');
  await expectOverview(page);
  await selectTestApplication(page);
  let release!: () => void;
  const gate = new Promise<void>(resolve => { release = resolve; });
  let original = '';
  let oldOrder = '';
  await page.route('**/api/GamePlayerOrder/Page', async route => {
    const response = await route.fetch();
    original = await route.request().headerValue('x-application-id') ?? '';
    const rows = readField((await response.json()).data, 'items') as unknown[];
    oldOrder = String(readField(rows[0], 'id'));
    await gate;
    await route.fulfill({ response });
  }, { times: 1 });
  try {
    await navigateByMenu(page, '玩家订单', '商业化');
    await expect.poll(() => oldOrder).toMatch(/^[1-9]\d*$/);
    expect(original).toMatch(/^[1-9]\d*$/);
    await selectTestApplication(page, second);
  } finally {
    release();
  }
  const pending = waitForApiResponse(page, 'GamePlayerOrder/Page', 'POST', r => r.ok()
    && r.request().headers()['x-application-id'] !== original);
  await navigateByMenu(page, '玩家订单', '商业化');
  const current = await pending;
  expect(current.request().headers()['x-application-id']).toMatch(/^[1-9]\d*$/);
  expect(readField((await current.json()).data, 'items')).toEqual([]);
  const orders = page.locator('.gamePlayerOrder-container');
  await expect(orders).toBeVisible();
  await expect(orders.locator('.crud-data-table-empty')).toBeVisible();
  await expect(orders).not.toContainText(oldOrder);
  await shot(page, 'c424-application-switch');
  expect(errors).toEqual([]);
});
