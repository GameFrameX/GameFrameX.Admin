import { test, expect } from '@playwright/test';
import { ADMIN_ROOTS, SUPERADMIN_ROOTS, expectOverview, shot, navigateByMenu, superadminPage, selectTestApplication } from '../helpers';
import { waitForApiResponse } from '../api-response';
import { renderedMenuGroups } from '../module-coverage';

test('显式应用管理员授权后普通账号的单 shell 根组清单一致', async ({ page }) => {
  await page.goto('/');
  await selectTestApplication(page);
  await expectOverview(page);
  expect((await renderedMenuGroups(page)).map(entry => entry.group)).toEqual([...ADMIN_ROOTS]);
  await shot(page, 'admin-nine-roots');
});

test('显式应用管理员授权后超管的单 shell 根组清单一致', async ({ browser }) => {
  const page = await superadminPage(browser);
  try {
    await page.goto('/');
    await selectTestApplication(page);
    await expectOverview(page);
    expect((await renderedMenuGroups(page)).map(entry => entry.group)).toEqual([...SUPERADMIN_ROOTS]);
    await shot(page, 'superadmin-nine-roots');
    await navigateByMenu(page, '应用管理', '系统');
    await expect(page).toHaveURL(/#\/platform\/system\/applications$/);
    const audit = waitForApiResponse(page, 'GlobalLogOperation/Page');
    await navigateByMenu(page, '全局审计', '审计');
    const result = await audit;
    expect(result.status()).toBe(200);
    expect(result.request().headers()['x-application-id']).toBeUndefined();
    await expect(page).toHaveURL(/#\/platform\/audit\/global$/);
    await expect(page.getByRole('heading', { name: '全局审计', exact: true })).toBeVisible();
    await shot(page, 'platform-global-audit');
  } finally {
    await page.context().close();
  }
});
