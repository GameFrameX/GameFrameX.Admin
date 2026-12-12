import { test, expect } from '@playwright/test';
import { SUPERADMIN_ROOTS, SUPERADMIN_STATE, signIn, shot, selectTestApplication, expectOverview } from './helpers';
import { renderedMenuGroups } from './module-coverage';
import { createTestApplication, findAccountId, grantTestApplicationAdministrator, isolatedAdminOrigin } from './admin-stack';

test('sign in as superadmin', async ({ page }) => {
  isolatedAdminOrigin();
  await signIn(page, process.env.E2E_SUPERADMIN_ACCOUNT ?? 'superadmin', process.env.E2E_SUPERADMIN_PASSWORD ?? '123456');
  // 新装零成员时先证明无业务导航，再由创建者经正式页面建立回归应用。
  if (await page.locator('.application-selector .p-select').isDisabled()) {
    const roots = (await renderedMenuGroups(page)).map(group => group.group);
    for (const business of ['总览', '区服', '内容运营', '在线运维', '玩家', '商业化', 'C 端交付']) expect(roots).not.toContain(business);
    await shot(page, 'superadmin-without-application-grant');
  }
  await createTestApplication(page);
  const account = process.env.E2E_ACCOUNT;
  if (!account) throw new Error('E2E_ACCOUNT 必须指定本组独占账号');
  const userId = await findAccountId(page, account);
  await grantTestApplicationAdministrator(page, userId, account);
  await selectTestApplication(page);
  await page.goto('/');
  await expectOverview(page);
  expect((await renderedMenuGroups(page)).map(group => group.group)).toEqual([...SUPERADMIN_ROOTS]);
  await shot(page, 'superadmin-system-overview');
  await page.context().storageState({ path: SUPERADMIN_STATE });
});
