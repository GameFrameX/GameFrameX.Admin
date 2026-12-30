import { expect, test } from '@playwright/test';
import { expectOverview, navigateByMenu, shot } from './helpers';
import { waitForApiResponse } from './api-response';

test('渠道导出沿用当前应用，平台应用列表不携带应用头', async ({ page }) => {
  const applications = waitForApiResponse(page, 'application/myList');
  await page.goto('/');
  await expectOverview(page);
  expect((await applications).request().headers()['x-application-id']).toBeUndefined();

  const listing = waitForApiResponse(page, 'channelDefinition/page');
  await navigateByMenu(page, '渠道定义', 'C 端交付');
  const applicationId = (await listing).request().headers()['x-application-id'];
  expect(applicationId).toMatch(/^[1-9]\d*$/);
  await expect(page.locator('.crud-data-table')).toBeVisible();

  const exporting = waitForApiResponse(page, 'channelDefinition/export');
  await page.locator('.crud-data-table').getByRole('button', { name: '导出', exact: true }).click();
  const response = await exporting;
  expect(response.request().headers()['x-application-id']).toBe(applicationId);
  expect(response.request().postDataJSON().columns.length).toBeGreaterThan(0);
  if (response.status() === 204) {
    await expect(page.getByText('没有数据可以导出')).toBeVisible();
  } else {
    expect(response.status()).toBe(200);
    expect(response.headers()['content-type']).toContain('spreadsheetml');
  }
  await shot(page, 'application-channel-export');
});
