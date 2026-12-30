import { waitForApiResponse } from './api-response';
import { expect, type Page } from '@playwright/test';
import { test } from './anonymous';
import {isolatedAdminOrigin, preparePlatformAccount, readField} from './admin-stack';
import { navigateByMenu, shot, logoutByMenu, signIn, selectTestApplication } from './helpers';

async function signInToApplicationContext(page: Page, account: string, password: string) {
    await signIn(page, account, password, 'application');
    await expect(page).toHaveURL(/#\/application-context$/);
}

async function switchApplication(page: Page, name: string, applicationId: string) {
    await selectTestApplication(page, name, applicationId);
    await expect(page).toHaveURL(/#\/application-context$/);
}

test('真实创建与授权选择、A/B 数据隔离、晚到响应、刷新恢复及零授权旧链接', async ({page, createAnonymousPage}) => {
    test.setTimeout(180_000);
    isolatedAdminOrigin();
    const paths: {path: string; method: string; applicationId: string | null}[] = [];
    page.on('request', request => {
        const path = new URL(request.url()).pathname;
        if (path.startsWith('/api/')) paths.push({path, method: request.method(), applicationId: request.headers()['x-application-id'] ?? null});
    });
    await signInToApplicationContext(page, process.env.E2E_SUPERADMIN_ACCOUNT!, process.env.E2E_SUPERADMIN_PASSWORD!);
    const marker = `shell-${Date.now()}`;
    const names = [`${marker}-A`, `${marker}-B`];
    const ids: string[] = [];
    for (const [index, name] of names.entries()) {
        await navigateByMenu(page, '应用管理', '系统');
        await page.getByRole('button', {name: '创建应用', exact: true}).click();
        await page.getByLabel('应用名称', {exact: true}).fill(name);
        await page.getByLabel('应用编码', {exact: true}).fill(`shell${Date.now()}${index}`);
        const created = waitForApiResponse(page, 'application/add');
        await page.getByRole('dialog').getByRole('button', {name: '保存', exact: true}).click();
        const envelope = await (await created).json();
        expect(envelope.code).toBe(0);
        const id = String(readField(envelope.data, 'id'));
        expect(id).toMatch(/^[1-9]\d*$/);
        ids.push(id);
        const selector = page.getByRole('combobox', {name: '选择应用', exact: true});
        await expect(selector).toContainText(name);
        await expect(selector).toBeEnabled();
        await expect(page).toHaveURL(/#\/application-context$/);
    }
    await switchApplication(page, names[0], ids[0]);
    const mailPage = waitForApiResponse(page, 'gameMailTemplateCategory/page');
    await navigateByMenu(page, '模板分类', '内容运营');
    expect((await mailPage).request().headers()['x-application-id']).toBe(ids[0]);
    await page.getByRole('button', {name: '新增', exact: true}).click();
    await page.getByRole('dialog').getByRole('textbox').first().fill(`${marker}-private-A`);
    const saved = waitForApiResponse(page, 'gameMailTemplateCategory/add');
    await page.getByRole('dialog').getByRole('button', {name: '确定', exact: true}).click();
    expect((await (await saved).json()).code).toBe(0);
    await expect(page.getByRole('row').filter({hasText: `${marker}-private-A`})).toBeVisible();
    await shot(page, 'authorized-A-real-record');

    await switchApplication(page, names[1], ids[1]);
    const readB = waitForApiResponse(page, 'gameMailTemplateCategory/page');
    await navigateByMenu(page, '模板分类', '内容运营');
    expect((await readB).request().headers()['x-application-id']).toBe(ids[1]);
    await expect(page.getByRole('row').filter({hasText: `${marker}-private-A`})).toHaveCount(0);
    await shot(page, 'authorized-B-no-A-data');
    await page.reload();
    await expect(page.getByRole('combobox', {name: '选择应用', exact: true})).toContainText(names[1]);
    await expect(page.getByRole('row').filter({hasText: `${marker}-private-A`})).toHaveCount(0);

    await switchApplication(page, names[0], ids[0]);
    // TS 5.3 标准库尚无 Promise.withResolvers；此门闩只延迟真实 API 响应，不替换业务数据。
    let release!: () => void;
    const gate = new Promise<void>(resolve => { release = resolve; });
    let captured = false;
    await page.route('**/api/gameMailTemplateCategory/page', async route => {
        if (route.request().headers()['x-application-id'] !== ids[0]) { await route.continue(); return; }
        const response = await route.fetch();
        captured = true;
        await gate;
        await route.fulfill({response}).catch(() => undefined);
    });
    await navigateByMenu(page, '模板分类', '内容运营');
    await expect.poll(() => captured).toBe(true);
    await switchApplication(page, names[1], ids[1]);
    release();
    await navigateByMenu(page, '模板分类', '内容运营');
    await expect(page.getByRole('row').filter({hasText: `${marker}-private-A`})).toHaveCount(0);
    await shot(page, 'late-A-response-cannot-repopulate-B');
    await page.unroute('**/api/gameMailTemplateCategory/page');

    expect(paths.filter(item => item.path === '/api/application/myList').every(item => item.applicationId === null)).toBe(true);
    expect(paths.filter(item => item.path === '/api/application/add').every(item => item.applicationId === null)).toBe(true);
    await test.info().attach('actual-request-contexts', {body: JSON.stringify(paths, null, 2), contentType: 'application/json'});

    const emptyAccount = `e2e0${Date.now()}`;
    const emptyPassword = await preparePlatformAccount(page, emptyAccount, '零应用授权用例');
    const empty = await createAnonymousPage();
    const emptyList = waitForApiResponse(empty, 'application/myList');
    await signInToApplicationContext(empty, emptyAccount, emptyPassword);
    const emptyData = (await (await emptyList).json()).data;
    expect({items: readField(emptyData, 'items'), total: readField(emptyData, 'total')}).toEqual({items: [], total: 0});
    await expect(empty.getByText('暂无已授权应用', {exact: true})).toBeVisible();
    await expect(empty.locator('.p-panelmenu a').filter({hasText: '模板分类'})).toHaveCount(0);
    await expect(empty.locator('body')).not.toContainText(names[0]);
    await expect(empty.locator('body')).not.toContainText(names[1]);
    await empty.goto('/#/noticeCenter/mail/gameMailTemplateCategoryEntity');
    await expect(empty.locator('body')).not.toContainText(`${marker}-private-A`);
    await expect(empty.locator('.gameMailTemplateCategoryEntity-container')).toHaveCount(0);
    await shot(empty, 'zero-grant-old-link-has-no-data');
    await empty.context().close();
    await logoutByMenu(page);
    await signInToApplicationContext(page, emptyAccount, emptyPassword);
    await expect(page.getByText('暂无已授权应用', {exact: true})).toBeVisible();
    await expect(page.locator('body')).not.toContainText(names[0]);
    await expect(page.locator('body')).not.toContainText(names[1]);
    await shot(page, 'logout-and-change-account-clears-application');
    await page.setViewportSize({width: 390, height: 844});
    const mobileSelector = page.getByRole('combobox', {name: '选择应用', exact: true});
    await expect(mobileSelector).toBeVisible();
    const bounds = await mobileSelector.boundingBox();
    expect(bounds).not.toBeNull();
    expect(bounds!.x).toBeGreaterThanOrEqual(0);
    expect(bounds!.x + bounds!.width).toBeLessThanOrEqual(390);
    await shot(page, 'mobile-application-empty-state');
});
