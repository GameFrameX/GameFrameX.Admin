import { expect, test } from '@playwright/test';
import { expectApiSuccess, waitForApiResponse } from './api-response';
import { navigateByMenu, shot, superadminPage } from './helpers';

test('参数配置的分组下拉加载辅助接口返回的选项', async ({ browser }) => {
  const page = await superadminPage(browser);
  try {
    await page.goto('/');
    const groups = waitForApiResponse(page, 'SystemConfig/GroupList', 'GET');
    await navigateByMenu(page, '参数配置', '系统');
    const { data } = await expectApiSuccess(await groups);
    expect(data.length).toBeGreaterThan(0);
    await page.locator('.sys-config-container .search-form .p-autocomplete-dropdown').first().click();
    await expect(page.getByRole('option', { name: data[0], exact: true })).toBeVisible();
    await shot(page, 'system-config-permission-source');
  } finally {
    await page.context().close();
  }
});
