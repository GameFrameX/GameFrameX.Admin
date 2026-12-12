import { test, expect } from '@playwright/test';
import { ADMIN_ROOTS, ADMIN_STATE, shot, signIn, selectTestApplication, expectOverview } from './helpers';
import { renderedMenuGroups } from './module-coverage';
import { ensureMergeReviewer, findAccountId, grantTestApplicationAdministrator, isolatedAdminOrigin } from './admin-stack';
test('sign in as admin', async ({ page }) => {
  isolatedAdminOrigin();
  const account = process.env.E2E_ACCOUNT ?? 'admin';
  const password = process.env.E2E_PASSWORD ?? '123456';
  // 平台身份不赋予应用权；前置超管 setup 已通过正式成员管理明确授予本应用。
  await signIn(page, account, password);
  await selectTestApplication(page);
  await expectOverview(page);
  expect((await renderedMenuGroups(page)).map(group => group.group)).toEqual([...ADMIN_ROOTS]);
  await shot(page, 'admin-authorized-nine-roots');
  // 合服复核人走产品路径准备：引导出来的 admin 在「账号管理」真实界面创建并重置口令
  await ensureMergeReviewer(page, process.env.E2E_MERGE_REVIEWER_NAME ?? 'e2e_merge_reviewer', 'E2E 合服复核人');
  const reviewer = process.env.E2E_MERGE_REVIEWER_NAME ?? 'e2e_merge_reviewer';
  await grantTestApplicationAdministrator(page, await findAccountId(page, reviewer), reviewer);
  await page.goto('/');
  await expectOverview(page);
  await page.context().storageState({ path: ADMIN_STATE });
});
