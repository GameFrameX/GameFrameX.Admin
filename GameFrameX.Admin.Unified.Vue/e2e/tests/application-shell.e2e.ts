import { waitForApiResponse } from './api-response';
import { expect, type Page } from '@playwright/test';
import { test } from './anonymous';
import {isolatedAdminOrigin, preparePlatformAccount, readField} from './admin-stack';
import { navigateByMenu, shot, logoutByMenu, signIn, selectTestApplication } from './helpers';

async function signInToApplicationContext(page: Page, account: string, password: string) {
    await signIn(page, account, password, 'application');
    await expect(page).toHaveURL(/#\/platform\/application\/context$/);
}

async function switchApplication(page: Page, name: string, applicationId: string) {
    const original = page.url().split('?')[0].replace(/\/application\/\d+\//, '/application/' + applicationId + '/');
    await selectTestApplication(page, name, applicationId);
    await expect(page).toHaveURL(original);
}

test('真实创建与授权选择、A/B 数据隔离、晚到响应、刷新恢复及零授权旧链接', async ({page, createAnonymousPage}) => {
    test.setTimeout(180_000);
    isolatedAdminOrigin();
    const paths: {path: string; method: string; applicationId: string | null}[] = [];
    page.on('request', request => {
        const path = new URL(request.url()).pathname;
        if (path.startsWith('/api/')) paths.push({path, method: request.method(), applicationId: request.headers()['x-application-id'] ?? null});
    });
    await signIn(page, process.env.E2E_SUPERADMIN_ACCOUNT!, process.env.E2E_SUPERADMIN_PASSWORD!, 'application');
    const marker = `shell-${Date.now()}`;
    const names = [`${marker}-A`, `${marker}-B`];
    const ids: string[] = [];
    for (const [index, name] of names.entries()) {
        await navigateByMenu(page, '应用管理', '系统');
        await page.getByRole('button', {name: '创建应用', exact: true}).click();
        await page.getByLabel('应用名称', {exact: true}).fill(name);
        await page.getByLabel('应用编码', {exact: true}).fill(`shell${Date.now()}${index}`);
        const created = waitForApiResponse(page, 'Application/Add');
        await page.getByRole('dialog').getByRole('button', {name: '保存', exact: true}).click();
        const envelope = await (await created).json();
        expect(envelope.code).toBe(0);
        const id = String(readField(envelope.data, 'id'));
        expect(id).toMatch(/^[1-9]\d*$/);
        ids.push(id);
        const selector = page.getByRole('combobox', {name: '选择应用', exact: true});
        await expect(selector).toContainText(name);
        await expect(selector).toBeEnabled();
        await expect(page).toHaveURL(new RegExp('#/application/' + id + '/dashboard/home$'));
    }
    await switchApplication(page, names[0], ids[0]);
    const mailPage = waitForApiResponse(page, 'GameMailTemplateCategory/Page');
    await navigateByMenu(page, '模板分类', '内容运营');
    expect((await mailPage).request().headers()['x-application-id']).toBe(ids[0]);
    await page.getByRole('button', {name: '新增', exact: true}).click();
    await page.getByRole('dialog').getByRole('textbox').first().fill(`${marker}-private-A`);
    const saved = waitForApiResponse(page, 'GameMailTemplateCategory/Add');
    await page.getByRole('dialog').getByRole('button', {name: '确定', exact: true}).click();
    expect((await (await saved).json()).code).toBe(0);
    await expect(page.getByRole('row').filter({hasText: `${marker}-private-A`})).toBeVisible();
    await shot(page, 'authorized-A-real-record');

    const originalAddress = page.url();
    const otherTab = await page.context().newPage();
    const otherRead = waitForApiResponse(otherTab, 'GameMailTemplateCategory/Page');
    await otherTab.goto(originalAddress);
    expect((await otherRead).request().headers()['x-application-id']).toBe(ids[0]);
    const filtered = waitForApiResponse(page, 'GameMailTemplateCategory/Page');
    await page.goto(page.url() + '?playerId=123&serverId=456#record');
    await filtered;
    await expect(page.getByRole('row').filter({hasText: `${marker}-private-A`})).toBeVisible();
    const readB = waitForApiResponse(page, 'GameMailTemplateCategory/Page');
    await switchApplication(page, names[1], ids[1]);
    expect((await readB).request().headers()['x-application-id']).toBe(ids[1]);
    await expect(page.getByRole('row').filter({hasText: `${marker}-private-A`})).toHaveCount(0);
    await shot(page, 'authorized-B-no-A-data');
    const retainedAddress = page.url();
    const independentRead = waitForApiResponse(otherTab, 'GameMailTemplateCategory/Page');
    await otherTab.reload();
    expect((await independentRead).request().headers()['x-application-id']).toBe(ids[0]);
    await expect(otherTab).toHaveURL(originalAddress);
    await expect(otherTab.getByRole('row').filter({hasText: `${marker}-private-A`})).toBeVisible();
    await shot(otherTab, 'independent-tab-A');
    await otherTab.close();
    const backRead = waitForApiResponse(page, 'GameMailTemplateCategory/Page');
    await page.goBack();
    expect((await backRead).request().headers()['x-application-id']).toBe(ids[0]);
    await expect(page.getByRole('row').filter({hasText: `${marker}-private-A`})).toBeVisible();
    const forwardRead = waitForApiResponse(page, 'GameMailTemplateCategory/Page');
    await page.goForward();
    expect((await forwardRead).request().headers()['x-application-id']).toBe(ids[1]);
    await expect(page).toHaveURL(retainedAddress);
    const reloadRead = waitForApiResponse(page, 'GameMailTemplateCategory/Page');
    await page.reload();
    expect((await reloadRead).request().headers()['x-application-id']).toBe(ids[1]);
    await expect(page).toHaveURL(retainedAddress);
    await expect(page.getByRole('combobox', {name: '选择应用', exact: true})).toContainText(names[1]);
    await expect(page.getByRole('row').filter({hasText: `${marker}-private-A`})).toHaveCount(0);

    // TS 5.3 标准库尚无 Promise.withResolvers；此门闩只延迟真实 API 响应，不替换业务数据。
    let release!: () => void;
    const gate = new Promise<void>(resolve => { release = resolve; });
    let captured = false;
    await page.route('**/api/GameMailTemplateCategory/Page', async route => {
        if (route.request().headers()['x-application-id'] !== ids[0]) { await route.continue(); return; }
        const response = await route.fetch();
        captured = true;
        await gate;
        await route.fulfill({response}).catch(() => undefined);
    });
    await switchApplication(page, names[0], ids[0]);
    await expect.poll(() => captured).toBe(true);
    await switchApplication(page, names[1], ids[1]);
    release();
    await expect(page.locator('.gameMailTemplateCategoryEntity-container')).toBeVisible();
    await expect(page.getByRole('row').filter({hasText: `${marker}-private-A`})).toHaveCount(0);
    await shot(page, 'late-A-response-cannot-repopulate-B');
    await page.unroute('**/api/GameMailTemplateCategory/Page');

    await navigateByMenu(page, '开服向导', '区服');
    const draft = page.locator('#provision-server-id');
    await draft.fill('123456');
    const selector = page.getByRole('combobox', {name: '选择应用', exact: true});
    const chooseFirst = async () => {
        await selector.click();
        await page.getByRole('option', {name: names[0], exact: true}).click();
    };
    await chooseFirst();
    const confirmation = page.getByRole('alertdialog');
    await confirmation.getByRole('button', {name: '取消'}).click();
    await expect(selector).toContainText(names[1]);
    await expect(draft).toHaveValue('123456');
    const wizardAddress = page.url();
    await page.getByRole('button', {name: '深色模式'}).click();
    await expect(page.locator('html')).toHaveClass(/dark/);
    await chooseFirst();
    await expect(confirmation).toContainText('未保存');
    await shot(page, 'dark-switch-confirmation');
    await confirmation.getByRole('button', {name: /确定|确认/}).click();
    await expect(selector).toContainText(names[0]);
    await expect(selector).toBeEnabled();
    await expect(page).toHaveURL(wizardAddress.replace('/' + ids[1] + '/', '/' + ids[0] + '/'));
    await expect(draft).toHaveValue('');
    await shot(page, 'retained-wizard-cleared-draft');

    expect(paths.filter(item => item.path === '/api/Application/MyList').every(item => item.applicationId === null)).toBe(true);
    expect(paths.filter(item => item.path === '/api/Application/Add').every(item => item.applicationId === null)).toBe(true);
    await test.info().attach('actual-request-contexts', {body: JSON.stringify(paths, null, 2), contentType: 'application/json'});

    const emptyAccount = `e2e0${Date.now()}`;
    const emptyPassword = await preparePlatformAccount(page, emptyAccount, '零应用授权用例');
    const empty = await createAnonymousPage();
    const emptyList = waitForApiResponse(empty, 'Application/MyList');
    await signInToApplicationContext(empty, emptyAccount, emptyPassword);
    const emptyData = (await (await emptyList).json()).data;
    expect({items: readField(emptyData, 'items'), total: readField(emptyData, 'total')}).toEqual({items: [], total: 0});
    await expect(empty.getByText('暂无已授权应用', {exact: true})).toBeVisible();
    await expect(empty.locator('.p-panelmenu a').filter({hasText: '模板分类'})).toHaveCount(0);
    await expect(empty.locator('body')).not.toContainText(names[0]);
    await expect(empty.locator('body')).not.toContainText(names[1]);
    await empty.goto(originalAddress);
    await expect(empty).toHaveURL(/#\/platform\/application\/context$/);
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

    const deepLink = await createAnonymousPage();
    const linkedRead = waitForApiResponse(deepLink, 'GameMailTemplateCategory/Page');
    await signIn(deepLink, process.env.E2E_SUPERADMIN_ACCOUNT!, process.env.E2E_SUPERADMIN_PASSWORD!, 'menu', originalAddress);
    expect((await linkedRead).request().headers()['x-application-id']).toBe(ids[0]);
    await expect(deepLink).toHaveURL(originalAddress);
    await expect(deepLink.getByRole('row').filter({hasText: `${marker}-private-A`})).toBeVisible();
    await shot(deepLink, 'login-returns-to-application-link');
});
