import { expect, test, type Locator, type Page, type Response } from '@playwright/test';
import { anonPage, navigateByMenu, openPlatformJobs, shot, superadminPage } from './helpers';
import { pageServerSelector, selectServerOption } from './server-selection';
import { readField } from './admin-stack';

const formDialog = (page: Page) => page.getByRole('dialog').last();

async function expectMarker(form: Locator, field: string, required: boolean) {
  const escaped = field.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const label = form.locator('label').filter({ hasText: new RegExp(`^${escaped}\\s*\\*?$`) });
  await expect(label, field).toBeVisible();
  const marker = label.locator('.form-label-required');
  if (required) {
    await expect(marker, `${field} 必填标记`).toBeVisible();
  } else {
    await expect(marker, `${field} 可选`).toHaveCount(0);
  }
}

const addForms = [
  { root: '商业化', leaf: '游戏物品', required: ['配置ID', '名称'], optional: ['详细描述'] },
  { root: '商业化', leaf: '道具', required: ['商品名称', '商品图', '零售价', '实际售价'], optional: ['商品描述'] },
  { root: '内容运营', leaf: '奖励模板', required: ['奖励明细'], optional: ['详细描述'] },
  { root: '内容运营', leaf: '游戏内横幅公告', required: ['内容'], optional: ['开始时间', '结束时间'] },
  { root: '区服', leaf: '游戏区服', required: ['名称'], optional: ['服务器最后一次维护或更新的日期'] },
  { root: '区服', leaf: '容器镜像', required: ['名称'], optional: ['详细描述'] },
  { root: 'C 端交付', leaf: '版本更新检查', required: ['公告内容'], optional: ['公告标题'] },
] as const;

for (const form of addForms) {
  test(`${form.leaf} 新增逐字段显示必填标记`, async ({ page }) => {
    await page.goto('/');
    await navigateByMenu(page, form.leaf, form.root);
    await page.getByRole('button', { name: '新增', exact: true }).click();
    const dialog = formDialog(page);
    for (const field of form.required) {
      await expectMarker(dialog, field, true);
    }
    if ('optional' in form) {
      for (const field of form.optional) {
        await expectMarker(dialog, field, false);
      }
    }
    await shot(page, `${form.leaf}-required-labels`);
  });
}

test('玩家分群的空条件行可选，已填写的条件行需要三个字段', async ({ page }) => {
  // 此用例在密集表单巡检后冷启动，隔开宿主的一秒请求限流窗口。
  await new Promise(resolve => setTimeout(resolve, 1100));
  await page.goto('/');
  await navigateByMenu(page, '玩家分群', '在线运维');
  await selectServerOption(page, pageServerSelector(page), process.env.E2E_SERVER_NAME);
  await page.getByRole('button', { name: '新增', exact: true }).click();
  const dialog = formDialog(page);
  await expectMarker(dialog, '分群名称', true);
  await expectMarker(dialog, '描述', false);
  const fields = ['选择字段', '选择操作符', '条件值'];
  for (const field of fields) await expectMarker(dialog, field, false);
  const value = dialog.getByRole('textbox', { name: '条件值', exact: true });
  await value.fill('1');
  for (const field of fields) await expectMarker(dialog, field, true);
  await shot(page, 'segment-active-condition-required-fields');
  await value.clear();
  for (const field of fields) await expectMarker(dialog, field, false);
});

test('编辑游戏物品时清空名称会显示校验错误且不发送更新请求', async ({ page }) => {
  await page.goto('/');
  await navigateByMenu(page, '游戏物品', '商业化');
  await page.locator('.p-datatable-tbody tr').getByRole('button', { name: '编辑', exact: true }).first().click();
  const dialog = formDialog(page);
  await expectMarker(dialog, '配置ID', true);
  await expectMarker(dialog, '名称', true);
  await dialog.locator('input[name="name"]').fill('');

  const updateRequests: string[] = [];
  page.on('request', request => {
    if (new URL(request.url()).pathname.endsWith('/gameGoods/update')) {
      updateRequests.push(request.method());
    }
  });
  await dialog.getByRole('button', { name: '确定', exact: true }).click();
  await expect(dialog.getByText('请输入名称', { exact: true })).toBeVisible();
  await expect(dialog).toBeVisible();
  expect(updateRequests).toEqual([]);
  await shot(page, 'goods-required-name-on-edit');
});

test('邮件的玩家列表随全服发送开关切换必填状态', async ({ page }) => {
  await page.goto('/');
  await navigateByMenu(page, '邮件', '内容运营');
  await page.getByRole('button', { name: '新增', exact: true }).click();
  const dialog = formDialog(page);
  const allPlayers = dialog.locator('label').filter({ hasText: /^是否发全部用户$/ })
    .locator('xpath=following-sibling::*[1]').getByRole('switch');
  await expectMarker(dialog, '玩家ID列表', true);
  await allPlayers.click();
  await expectMarker(dialog, '玩家ID列表', false);
  await allPlayers.click();
  await expectMarker(dialog, '玩家ID列表', true);
  await shot(page, 'mail-recipient-conditional-marker');
});

test('超管手写表单的字段标记与个人中心的两组校验一致', async ({ browser }) => {
  const page = await superadminPage(browser);
  try {
    await page.goto('/');
    await navigateByMenu(page, '开放接口身份', '系统');
    await page.getByRole('button', { name: '新增', exact: true }).click();
    const dialog = formDialog(page);
    for (const field of ['接口名称', '认证Token', '绑定用户']) {
      await expectMarker(dialog, field, true);
    }
    await shot(page, 'open-access-required-labels');
    await dialog.getByRole('button', { name: '取消', exact: true }).click();
    await navigateByMenu(page, '个人中心', '系统');
    for (const field of ['真实姓名', '手机号码', '出生日期']) {
      await expectMarker(page.getByRole('tabpanel').filter({ visible: true }), field, true);
    }
    await page.getByRole('tab', { name: '修改密码', exact: true }).click();
    for (const field of ['当前密码', '新密码', '确认密码']) {
      await expectMarker(page.getByRole('tabpanel').filter({ visible: true }), field, true);
    }
    await shot(page, 'profile-password-required-labels');
  } finally {
    await page.context().close();
  }
});

test('开服和新建合服计划显示必填标签，继续操作仍受必填条件约束', async ({ page }) => {
  await page.goto('/');
  await navigateByMenu(page, '开服向导', '区服');
  for (const field of ['模板区服', '新区服编号', '新区服名称', '游戏服 HTTP 管理地址']) {
    await expectMarker(page.locator('.provision-form'), field, true);
  }
  await expect(page.getByRole('button', { name: '创建并开服' })).toBeDisabled();
  await shot(page, 'provision-required-labels');

  await navigateByMenu(page, '合服', '区服');
  await page.getByRole('button', { name: '新建计划' }).click();
  const dialog = formDialog(page);
  for (const field of ['目标服', '源服', '原因']) {
    await expectMarker(dialog, field, true);
  }
  await expect(dialog.getByRole('button', { name: '生成计划' })).toBeDisabled();
  await shot(page, 'merge-required-labels');
});

test('新增任务触发器随类型显示间隔或 Cron 必填标记', async ({ browser }) => {
  const page = await superadminPage(browser);
  try {
    await page.goto('/');
    await openPlatformJobs(page);
    const job = page.locator('.p-datatable-tbody tr').filter({ hasText: 'job_auditRetention' });
    await job.locator('button:has(i.fa-circle-plus)').click();
    const dialog = formDialog(page);
    for (const field of ['触发器编号', '触发器类型', '间隔时间(ms)']) {
      await expectMarker(dialog, field, true);
    }
    await dialog.getByRole('combobox').first().click();
    await page.getByRole('option', { name: 'Cron表达式', exact: true }).click();
    await expectMarker(dialog, 'Cron表达式', true);
    await shot(page, 'job-trigger-required-labels');
  } finally {
    await page.context().close();
  }
});

test('库表新增和编辑标记表名、列名与描述', async ({ browser }) => {
  const page = await superadminPage(browser);
  try {
    await page.goto('/');
    await navigateByMenu(page, '库表管理', '系统');
    const database = page.getByRole('combobox', { name: '库名' });
    await database.click();
    await page.getByRole('option').first().click();
    await page.getByRole('button', { name: '增加表', exact: true }).click();
    const dialog = formDialog(page);
    await expectMarker(dialog, '表名称', true);
    await expectMarker(dialog, '描述', true);
    await expectMarker(dialog, '数据列信息', true);
    await shot(page, 'database-add-table-required');
    await dialog.getByRole('button', { name: '取消', exact: true }).click();

    await page.getByRole('combobox', { name: '表名' }).click();
    await page.getByRole('option', { name: /^system_config_entity\[/ }).click();
    await page.getByRole('button', { name: '表编辑', exact: true }).click();
    await expectMarker(dialog, '表名称', true);
    await expectMarker(dialog, '描述', true);
    await dialog.getByRole('button', { name: '取消', exact: true }).click();

    await page.getByRole('button', { name: '增加列', exact: true }).click();
    await expectMarker(dialog, '列名', true);
    await expectMarker(dialog, '描述', true);
    await dialog.getByRole('button', { name: '取消', exact: true }).click();

    await page.locator('.p-datatable-tbody tr').getByRole('button', { name: '编辑', exact: true }).first().click();
    await expectMarker(dialog, '列名', true);
    await expectMarker(dialog, '描述', true);
    await shot(page, 'database-edit-column-required');
  } finally {
    await page.context().close();
  }
});

test('登录表单显示账号和密码的必填标记', async ({ browser }) => {
  const page = await anonPage(browser);
  try {
    await page.goto('/');
    for (const id of ['login-account', 'login-password']) {
      await expect(page.locator(`label[for="${id}"] .form-label-required`)).toBeVisible();
    }
    await shot(page, 'login-required-markers');
  } finally {
    await page.context().close();
  }
});

test('全局配置的必填字段与可选字段有不同标记', async ({ browser }) => {
  const page = await superadminPage(browser);
  const configurations = [
    { menu: 'JWT配置', required: ['issuerSigningKey', 'validIssuer', 'validAudience', 'clockSkew'] },
    { menu: '密码策略配置', required: ['passwordStrengthValidation', 'passwordStrengthValidationMsg'] },
    { menu: '限流配置', required: ['permitLimit', 'windowSeconds', 'queueLimit'] },
    { menu: '日志配置', required: ['file-fileName', 'file-fileSizeLimitBytes', 'file-maxRollingFiles', 'db-minimumLevel', 'mon-bahLogLevel', 'mon-returnValueThreshold', 'mon-jsonBehavior'] },
    {
      menu: '图形验证码配置',
      required: ['captchaType', 'codeLength', 'expirySeconds', 'width', 'height', 'fontSize', 'fontFamily', 'backgroundColor',
        'bubbleMinRadius', 'bubbleMaxRadius', 'bubbleCount', 'bubbleThickness', 'interferenceLineCount', 'frameDelay', 'quality'],
      optional: ['foregroundColors'],
    },
  ];
  try {
    await page.goto('/');
    for (const config of configurations) {
      await navigateByMenu(page, config.menu, '系统');
      for (const field of config.required) {
        await expect(page.locator(`label[for="${field}"] .form-label-required`)).toBeVisible();
      }
      for (const field of config.optional ?? []) {
        await expect(page.locator(`label[for="${field}"]`)).toBeVisible();
        await expect(page.locator(`label[for="${field}"] .form-label-required`)).toHaveCount(0);
      }
      await shot(page, `${config.menu}-required-fields`);
    }
  } finally {
    await page.context().close();
  }
});

test('受控操作按当前命令标记唯一目标和方向', async ({ page }) => {
  await page.goto('/');
  await navigateByMenu(page, '玩家时间线', '在线运维');
  await selectServerOption(page, pageServerSelector(page), process.env.E2E_SERVER_NAME);
  await page.getByPlaceholder('请输入玩家 ID', { exact: true }).fill('e2e-marker-player');
  await page.getByRole('button', { name: '查询', exact: true }).click();
  await page.getByRole('button', { name: '受控操作', exact: true }).click();
  const form = page.locator('.onlineControlledOperation-container .form-grid').first();
  for (const field of ['命令类型', '复核人 ID', '理由（必填，进审计）']) {
    await expectMarker(form, field, true);
  }
  const command = form.locator('.onlineControlledOperation-kind');
  await command.click();
  await page.getByRole('option', { name: '取消 Ticket', exact: true }).click();
  await expectMarker(form, 'Ticket ID', true);
  await expect(form.getByText('方向', { exact: true })).toHaveCount(0);
  await command.click();
  await page.getByRole('option', { name: '暂停/恢复玩家', exact: true }).click();
  await expectMarker(form, '玩家 ID', true);
  await expectMarker(form, '方向', true);
  await expect(form.getByText('Ticket ID', { exact: true })).toHaveCount(0);
  await shot(page, 'controlled-operation-conditional-target');
  await command.click();
  await page.getByRole('option', { name: '结束异常对局', exact: true }).click();
  await expectMarker(form, 'Match ID', true);
  await expect(form.getByText('玩家 ID', { exact: true })).toHaveCount(0);
});

test('资产发放的每条明细都标记类型和数量，业务单号可选', async ({ page }) => {
  await page.goto('/');
  await navigateByMenu(page, '资产流水', '在线运维');
  await selectServerOption(page, pageServerSelector(page), process.env.E2E_SERVER_NAME);
  await page.locator('.onlineWalletLedger-grant-btn').click();
  const dialog = formDialog(page);
  for (const field of ['玩家 ID', '发放项', '货币/道具类型', '数量', '理由（必填，进审计）']) {
    await expectMarker(dialog, field, true);
  }
  await expectMarker(dialog, '业务单号（可选，幂等键）', false);
  await dialog.getByRole('button', { name: '添加项', exact: true }).click();
  await expect(dialog.locator('label[for="grant-type-1"] .form-label-required')).toBeVisible();
  await expect(dialog.locator('label[for="grant-quantity-1"] .form-label-required')).toBeVisible();
  await shot(page, 'asset-grant-required-per-item');
});

test('运营邮件与文件上传标记必须提供的内容', async ({ page }) => {
  await page.goto('/');
  await navigateByMenu(page, '运营邮件', '内容运营');
  await page.getByRole('button', { name: '新增', exact: true }).click();
  let dialog = formDialog(page);
  await expectMarker(dialog, '多语言标题', true);
  await expectMarker(dialog, '多语言正文', false);
  await shot(page, 'mail-campaign-title-required');
  await dialog.getByRole('button', { name: '取消', exact: true }).click();
  await navigateByMenu(page, '文件管理', '系统');
  await page.getByRole('button', { name: '上传文件', exact: true }).click();
  dialog = formDialog(page);
  await expect(dialog.locator('label').filter({ hasText: '点击上传' }).locator('.form-label-required')).toBeVisible();
  await shot(page, 'upload-file-required');
});

async function readProviderFields(response: Response): Promise<unknown[]> {
  expect(response.ok()).toBe(true);
  const result: unknown = await response.json();
  expect(readField(result, 'code')).toBe(0);
  const fields = readField(readField(result, 'data'), 'fields');
  expect(Array.isArray(fields)).toBe(true);
  return fields as unknown[];
}

async function assertProviderMarkers(dialog: Locator, response: Response) {
  const fields = await readProviderFields(response);
  expect(fields.length).toBeGreaterThan(0);
  for (const field of fields) {
    const label = readField(field, 'label');
    expect(typeof label).toBe('string');
    await expectMarker(dialog, String(label), readField(field, 'required') === true);
  }
  const withInstructions = fields.find(field => typeof readField(field, 'help') === 'string' && readField(field, 'help'));
  if (withInstructions) {
    const help = dialog.getByRole('button', { name: `${readField(withInstructions, 'label')}的说明`, exact: true });
    await expect(help).toHaveAttribute('aria-expanded', 'false');
    await help.click();
    const instructions = dialog.locator(`[id="${await help.getAttribute('aria-controls')}"]`);
    await expect(instructions).toContainText(String(readField(withInstructions, 'help')));
    await help.click();
    await expect(instructions).toBeHidden();
  }
}

test('广告、支付和对象存储按真实字段定义显示必填星标', async ({ page }) => {
  await page.goto('/');
  await navigateByMenu(page, '广告回调验签', 'C 端交付');
  let response = page.waitForResponse(result => new URL(result.url()).pathname === '/api/advertisementCallbackConfig/schema');
  await page.getByRole('button', { name: '新增', exact: true }).click();
  let dialog = formDialog(page);
  await assertProviderMarkers(dialog, await response);
  await shot(page, 'advertisement-provider-required-fields');
  await dialog.getByRole('button', { name: '取消', exact: true }).click();

  await navigateByMenu(page, '支付配置', 'C 端交付');
  await page.getByRole('button', { name: '新增', exact: true }).click();
  dialog = formDialog(page);
  await dialog.getByRole('combobox').first().click();
  response = page.waitForResponse(result => new URL(result.url()).pathname === '/api/gamePaymentConfig/schema');
  await page.getByRole('option').first().click();
  await assertProviderMarkers(dialog, await response);
  await shot(page, 'payment-provider-required-fields');
  await dialog.getByRole('button', { name: '取消', exact: true }).click();

  await navigateByMenu(page, '对象存储配置', '系统');
  response = page.waitForResponse(result => new URL(result.url()).pathname === '/api/objectStorageConfig/schema');
  await page.locator('.p-datatable-tbody tr').filter({ hasText: '默认本地存储' })
    .getByRole('button', { name: '编辑', exact: true }).click();
  dialog = formDialog(page);
  expect(await readProviderFields(await response)).toEqual([]);
  await expectMarker(dialog, '路径模板', true);
  await shot(page, 'object-storage-edit-required-fields');
  await dialog.getByRole('button', { name: '取消', exact: true }).click();

  await page.getByRole('button', { name: '新增', exact: true }).click();
  dialog = formDialog(page);
  await dialog.getByRole('combobox').first().click();
  response = page.waitForResponse(result => {
    const url = new URL(result.url());
    return url.pathname === '/api/objectStorageConfig/schema' && url.searchParams.get('provider') === 'qiniu';
  });
  await page.getByRole('option', { name: /七牛|Qiniu/i }).click();
  await assertProviderMarkers(dialog, await response);
  await shot(page, 'object-storage-cloud-provider-required-fields');
});
