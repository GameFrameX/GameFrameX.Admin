import { waitForApiResponse, expectApiSuccess } from './api-response';
import { expect } from '@playwright/test';
import { test } from './anonymous';
import { navigateByMenu, shot, signIn, selectTestApplication } from './helpers';

// 专用隔离验收账号须事先成为目标应用的可写成员；凭据只通过环境注入。

test('应用邮件模板分类：真实菜单新增、修改、删除闭环', async ({ page }) => {
  test.skip(!process.env.E2E_CRUD_APPLICATION_ID, '仅在显式配置应用成员及隔离目标应用时运行');
  const applicationId = process.env.E2E_CRUD_APPLICATION_ID;
  expect(applicationId, '隔离验收目标应用必须显式提供').toMatch(/^[1-9]\d*$/);
  await signIn(page, process.env.E2E_ACCOUNT!, process.env.E2E_PASSWORD!);
  if (process.env.E2E_APPLICATION_NAME) await selectTestApplication(page, process.env.E2E_APPLICATION_NAME, applicationId);
  const pageApi = waitForApiResponse(page, 'gameMailTemplateCategory/page');
  await navigateByMenu(page, '模板分类', '内容运营');
  const listing = await pageApi;
  expect(listing.request().headers()['x-application-id']).toBe(applicationId);
  await expectApiSuccess(listing);
  const name = `crud-app-${Date.now()}`;
  await page.getByRole('button', { name: '新增', exact: true }).click();
  const dialog = page.locator('.p-dialog:visible').last();
  await dialog.locator('input[type="text"]').first().fill(name);
  const created = waitForApiResponse(page, 'gameMailTemplateCategory/add');
  await dialog.getByRole('button', { name: /确定|保存/ }).click();
  const createResponse = await created;
  expect(createResponse.request().headers()['x-application-id']).toBe(applicationId);
  await expectApiSuccess(createResponse);
  const row = page.locator('.p-datatable-tbody tr').filter({ hasText: name });
  await expect(row).toBeVisible();
  await shot(page, 'application-category-created');
  await row.getByRole('button', { name: '编辑', exact: true }).click();
  await expect(dialog.locator('input[type="text"]').first()).toHaveValue(name);
  await dialog.locator('input[type="text"]').first().fill(name + '-updated');
  const updated = waitForApiResponse(page, 'gameMailTemplateCategory/update');
  await dialog.getByRole('button', { name: /确定|保存/ }).click();
  const updateResponse = await updated;
  await expectApiSuccess(updateResponse);
  const changed = page.locator('.p-datatable-tbody tr').filter({ hasText: name + '-updated' });
  await expect(changed).toBeVisible();
  await shot(page, 'application-category-updated');
  await changed.getByRole('button', { name: '删除', exact: true }).click();
  const deleted = waitForApiResponse(page, 'gameMailTemplateCategory/delete');
  await page.locator('.p-confirmdialog:visible').getByRole('button', { name: /确定|确认|是/ }).click();
  const deleteResponse = await deleted;
  await expectApiSuccess(deleteResponse);
  await expect(changed).toHaveCount(0);
  await shot(page, 'application-category-deleted');
});
