import { test, expect } from '@playwright/test';
import { ADMIN_ROOTS, SUPERADMIN_ROOTS, expectOverview, shot, superadminPage, selectTestApplication } from '../helpers';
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
  } finally {
    await page.context().close();
  }
});
