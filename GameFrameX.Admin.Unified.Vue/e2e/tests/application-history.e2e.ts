import { waitForApiResponse } from './api-response';
import { expect, type Page, type Request } from '@playwright/test';
import { test, type CreateAnonymousPage } from './anonymous';
import { writeFileSync } from 'node:fs';
import { navigateByMenu, shot, signIn, selectTestApplication } from './helpers';
import { restoreServerPreference } from './server-selection';
import { readField } from './admin-stack';

const application = (page: Page) => page.getByRole('combobox', { name: '选择应用', exact: true });
const orders = '.gamePlayerOrder-container';
const oldContent = /operations-edge-A|Operations A2|operations-order-[01]/;
const scenarios = ['back', 'forward', 'tab', 'reload', 'navigate', 'allowed', 'failure'] as const;
const myList = '**/api/application/myList*';

interface MembershipProbe {
  checking: boolean;
  shell: boolean;
  dialog: boolean;
  oldText: boolean;
}

declare global {
  interface Window {
    historyMembershipProbe?: MembershipProbe;
    historyAccessFrames?: MembershipProbe[];
    armHistoryFrames?: boolean;
  }
}

// 直接在浏览器创建 XHR 时采样，排除“请求发出后 DOM 才消失”的假阳性。
function observeMembershipRequest() {
  const sample = () => ({
    checking: !!document.querySelector('[data-testid="route-access"]'),
    shell: !!document.querySelector('.layout-shell'),
    dialog: !!document.querySelector('.p-dialog, .p-drawer'),
    oldText: /operations-edge-A|Operations A2|operations-order-[01]/.test(document.body.innerText),
  });
  window.addEventListener('popstate', () => {
    if (!window.armHistoryFrames) return;
    const frames: MembershipProbe[] = [];
    window.historyAccessFrames = frames;
    const frame = () => {
      if (!window.armHistoryFrames) return;
      frames.push(sample());
      requestAnimationFrame(frame);
    };
    requestAnimationFrame(frame);
  }, true);
  XMLHttpRequest.prototype.open = new Proxy(XMLHttpRequest.prototype.open, {
    apply(open, xhr, args) {
      if (new URL(String(args[1]), location.href).pathname === '/api/application/myList') window.historyMembershipProbe = sample();
      return Reflect.apply(open, xhr, args);
    },
  });
}

async function openWithServerPreference(page: Page, app: string, name: string, login?: () => Promise<string>) {
  // 默认应用会在登录过程中加载区服，不能等登录结束才开始监听。
  const applicationId = login ? process.env.E2E_OPERATIONS_APPLICATION_ID : undefined;
  const listing = waitForApiResponse(page, 'gameArea/page', 'POST',
    response => !applicationId || response.request().headers()['x-application-id'] === applicationId);
  if (login) await login();
  await selectTestApplication(page, app, applicationId);
  const response = await listing;
  const result = await response.json();
  expect(result.code).toBe(0);
  const areas = readField(result.data, 'items') as unknown[];
  const area = areas.find(item => readField(item, 'name') === name);
  expect(area).toBeTruthy();
  const id = String(readField(area, 'id'));
  const key = await restoreServerPreference(page, id, response.request().headers()['x-application-id']);
  return { key, id };
}

async function verifyMember(createAnonymousPage: CreateAnonymousPage, scenario: string, userId: string, withdraw: boolean, events: object[]) {
  const owner = await createAnonymousPage();
  try {
    const token = await signIn(owner, process.env.E2E_SUPERADMIN_ACCOUNT!, process.env.E2E_SUPERADMIN_PASSWORD!);
    const app = process.env.E2E_OPERATIONS_APPLICATION_ID!;
    const path = '/api/applicationMember/' + (withdraw ? 'revoke' : 'page');
    const result = await owner.request.post(process.env.E2E_ADMIN_API_URL + path, {
      headers: { Authorization: 'Bearer ' + token, 'X-Application-Id': app },
      data: withdraw ? { applicationId: app, userId, roleIds: [] } : { applicationId: app, account: 'history_' + scenario, page: 1, pageSize: 20 },
    });
    expect(result.status()).toBe(200);
    const body = await result.json();
    expect(body.code).toBe(0);
    if (!withdraw) expect(readField(body.data, 'total')).toBe(1);
    events.push({ event: 'administrator', path, status: result.status(), version: result.headers()['x-authorization-version'] });
  } finally {
    await owner.context().close();
  }
}

async function checkHidden(page: Page) {
  await expect(page.getByTestId('route-access')).toBeVisible();
  await expect(page.locator('.layout-shell, .p-dialog, .p-drawer, .p-datatable-tbody, .home-kpi')).toHaveCount(0);
  await expect(page.locator('body')).not.toContainText(oldContent);
}

function latch() {
  let release!: () => void;
  const promise = new Promise<void>(resolve => { release = resolve; });
  return { promise, release };
}

for (const scenario of scenarios) {
  test(`共享应用核权与历史恢复 ${scenario}`, async ({ page, createAnonymousPage }) => {
    const prefix = 'E2E_HISTORY_' + scenario.toUpperCase();
    expect(process.env[prefix + '_ID'], '需要联合夹具的专用账号').toBeTruthy();
    expect(process.env.E2E_ADMIN_API_URL).toMatch(/^http:\/\/127\.0\.0\.1:\d+$/);
    const events: object[] = [];
    const snapshots: object[] = [];
    const record = (tab: Page) => {
      tab.on('request', req => {
        const path = new URL(req.url()).pathname;
        if (path.startsWith('/api/')) events.push({ tab: tab === page ? 'source' : 'newtab', event: 'request', path, time: Date.now() });
      });
      const finish = (type: string, req: Request) => {
        const path = new URL(req.url()).pathname;
        if (path.includes('/api/gamePlayerOrder/summary')) events.push({ tab: tab === page ? 'source' : 'newtab', event: type, path, error: req.failure()?.errorText });
      };
      tab.on('requestfailed', req => finish('requestfailed', req));
      tab.on('requestfinished', req => finish('requestfinished', req));
      tab.on('response', res => {
        const path = new URL(res.url()).pathname;
        if (path.startsWith('/api/')) events.push({ tab: tab === page ? 'source' : 'newtab', event: 'response', path, status: res.status(), version: res.headers()['x-authorization-version'], time: Date.now() });
      });
    };
    const snapshot = async (tab: Page, phase: string) => {
      snapshots.push({ tab: tab === page ? 'source' : 'newtab', phase, hash: new URL(tab.url()).hash, text: await tab.locator('body').innerText() });
      await shot(tab, phase);
    };
    await page.context().addInitScript(observeMembershipRequest);
    record(page);
    const delayed = latch();
    const membership = latch();
    const oldResponseSettled = latch();
    try {
      const preference = await openWithServerPreference(page, 'operations-edge-A', 'Operations A2',
        () => signIn(page, 'history_' + scenario, process.env[prefix + '_PASSWORD']!));
      if (scenario === 'back') await navigateByMenu(page, '模板分类', '内容运营');
      await navigateByMenu(page, '玩家订单', '商业化');
      const rows = page.locator(orders + ' tbody tr').filter({ hasText: /operations-order-[01]/ });
      await expect(rows).toHaveCount(2);
      await expect(page.locator(orders + ' .surface-100').filter({ hasText: '总金额' }).locator('.text-2xl')).toHaveText('34');
      const saved = page.url();
      if (scenario === 'back' || scenario === 'tab') {
        const queued = latch();
        await page.route('**/api/gamePlayerOrder/summary*', async route => {
          const response = await route.fetch();
          events.push({ event: 'held-summary', status: response.status(), version: response.headers()['x-authorization-version'] });
          queued.release();
          await delayed.promise;
          try {
            await route.fulfill({ response });
            events.push({ event: 'released-summary' });
          } catch {
            events.push({ event: 'released-summary-after-cancellation' });
          } finally {
            oldResponseSettled.release();
          }
        }, { times: 1 });
        await page.getByRole('button', { name: '查询', exact: true }).click();
        await queued.promise;
      }
      await rows.first().getByRole('button', { name: '详情', exact: true }).click();
      await expect(page.getByRole('dialog')).toBeVisible();
      await snapshot(page, 'authorized-order-detail');
      if (['back', 'forward', 'allowed', 'failure'].includes(scenario)) {
        const trend = waitForApiResponse(page, 'gameHome/onlineTrend');
        await page.evaluate(() => { window.location.hash = '/dashboard/home'; });
        await trend;
        await page.waitForLoadState('networkidle');
        await expect(page.locator('.home-kpi').first()).toBeVisible();
        await expect(page.locator(orders + ', .p-dialog, .p-drawer')).toHaveCount(0);
        await snapshot(page, 'home-without-order-detail');
        if (scenario === 'forward') {
          // 首页伴随一次正式拒绝后的复核，等这批请求跨过宿主的一秒限流窗口。
          await new Promise(resolve => setTimeout(resolve, 1100));
          await page.goBack();
          await expect(rows).toHaveCount(2);
        }
      }
      await verifyMember(createAnonymousPage, scenario, process.env[prefix + '_ID']!, scenario !== 'allowed' && scenario !== 'failure', events);
      const target = scenario === 'tab' ? await page.context().newPage() : page;
      if (target !== page) record(target);
      const phases = events.length;
      const checked = latch();
      await target.route(myList, async route => {
        checked.release();
        await membership.promise;
        if (scenario === 'failure') await route.abort('failed');
        else await route.continue();
      }, { times: 1 });
      const historyStep = ['back', 'forward', 'allowed', 'failure'].includes(scenario);
      if (historyStep) await target.evaluate(() => { window.armHistoryFrames = true; });
      const navigation = scenario === 'tab' ? target.goto(saved) : scenario === 'reload' ? target.reload()
        : scenario === 'forward' ? target.goForward() : scenario === 'navigate'
          ? target.evaluate(() => { window.location.hash = '/dashboard/home'; }) : target.goBack();
      await checked.promise;
      try {
        const atRequest = await target.evaluate(() => window.historyMembershipProbe);
        expect(atRequest).toEqual({ checking: true, shell: false, dialog: false, oldText: false });
        snapshots.push({ phase: 'xhr-open', ...atRequest });
        await checkHidden(target);
        await snapshot(target, 'membership-pending');
        if (historyStep) {
          await expect.poll(() => target.evaluate(() => window.historyAccessFrames?.length ?? 0)).toBeGreaterThan(1);
          const frames = await target.evaluate(() => {
            window.armHistoryFrames = false;
            return window.historyAccessFrames!;
          });
          expect(frames.every(f => f.checking && !f.shell && !f.dialog && !f.oldText)).toBe(true);
          snapshots.push({ phase: 'before-membership-release', frames });
        }
        const firstRequest = events.slice(phases).find(e => 'event' in e && e.event === 'request');
        if (scenario !== 'tab' && scenario !== 'reload') expect(firstRequest).toMatchObject({ path: '/api/application/myList' });
      } finally {
        membership.release();
      }
      await navigation;
      if (scenario === 'failure') {
        await expect(target.getByTestId('route-access')).toContainText('应用加载失败');
        await checkHidden(target);
        await snapshot(target, 'membership-unavailable');
        await target.getByRole('button', { name: '重新加载应用' }).click();
      }
      if (scenario === 'allowed' || scenario === 'failure') {
        await expect(rows).toHaveCount(2);
        await expect(target.getByRole('dialog')).toHaveCount(0);
        expect(await target.evaluate(key => JSON.parse(localStorage.getItem(key)!), preference.key)).toBe(preference.id);
        if (scenario === 'allowed') {
          // 管理员核对成员、有权后退和下一次前进使用相同的回环 IP。
          await new Promise(resolve => setTimeout(resolve, 1100));
          const nextCheck = waitForApiResponse(page, 'application/myList');
          const trend = waitForApiResponse(page, 'gameHome/onlineTrend');
          await page.goForward();
          expect((await nextCheck).ok()).toBe(true);
          await trend;
          await expect(page.locator('.home-kpi').first()).toBeVisible();
          const activeTab = page.getByRole('tab', { name: /^运营首页/ });
          await expect(activeTab).toBeVisible();
          // 首页趋势拒绝会另发后台成员复核。只在标签刷新守卫的请求被扣住时断言，避免采到下一个响应。
          await new Promise(resolve => setTimeout(resolve, 1100));
          const atRefresh = latch();
          const resumeRefresh = latch();
          await page.route(myList, async route => {
            atRefresh.release();
            await resumeRefresh.promise;
            await route.continue();
          }, { times: 1 });
          const refresh = waitForApiResponse(page, 'gameHome/overview');
          try {
            await activeTab.getByRole('button', { name: '刷新', exact: true }).click();
            await atRefresh.promise;
            await checkHidden(page);
            expect(await page.evaluate(() => window.historyMembershipProbe)).toEqual({ checking: true, shell: false, dialog: false, oldText: false });
          } finally {
            resumeRefresh.release();
          }
          expect((await refresh).ok()).toBe(true);
        }
      } else {
        await expect(application(target)).toBeEnabled();
        await expect(target.locator('body')).not.toContainText(oldContent);
        await expect(target.locator(orders + ', .home-kpi, .p-dialog, .p-drawer')).toHaveCount(0);
        await expect(target.locator('.p-panelmenu a').filter({ hasText: '玩家订单' })).toHaveCount(0);
        await snapshot(target, 'revocation-settled');
        if (scenario === 'back') delayed.release();
        if (scenario === 'back') {
          await oldResponseSettled.promise;
          expect(events).toContainEqual(expect.objectContaining({ event: 'held-summary', status: 200 }));
          expect(events).toContainEqual(expect.objectContaining({ event: 'requestfailed', path: '/api/gamePlayerOrder/summary' }));
          await expect(target.locator(orders + ', .p-dialog')).toHaveCount(0);
          await expect(target.locator('body')).not.toContainText(oldContent);
          await snapshot(target, 'old-response-released');
        }
        expect(await target.evaluate(key => localStorage.getItem(key), preference.key)).toBeNull();
        const bPreference = await openWithServerPreference(target, 'operations-edge-B', 'Operations B1');
        await navigateByMenu(target, '玩家订单', '商业化');
        await expect(target.getByRole('row').filter({ hasText: 'operations-order-hidden' })).toBeVisible();
        await expect(target.locator('body')).not.toContainText(oldContent);
        expect(await target.evaluate(key => JSON.parse(localStorage.getItem(key)!), bPreference.key)).toBe(bPreference.id);
        if (scenario === 'tab') {
          const finished = page.waitForEvent('requestfinished', { predicate: req => req.url().includes('/api/gamePlayerOrder/summary') });
          delayed.release();
          await finished;
          await oldResponseSettled.promise;
          await snapshot(page, 'original-tab-after-its-response');
          await expect(target.getByRole('row').filter({ hasText: 'operations-order-hidden' })).toHaveCount(1);
          await expect(target.locator('body')).not.toContainText(oldContent);
          await snapshot(target, 'new-tab-after-original-response');
          const recheck = waitForApiResponse(page, 'application/myList');
          await page.evaluate(() => { location.hash = '/dashboard/home'; });
          expect((await recheck).ok()).toBe(true);
          await expect(page).toHaveURL(/#\/application-context$/);
          await expect(page.locator('body')).not.toContainText(oldContent);
          await snapshot(page, 'original-tab-after-navigation');
        }
      }
      await snapshot(target, 'final');
      if (scenario === 'back') {
        // B 的订单页之前是选择页，再前一项来自 A 的模板分类；同一账号在 B 也有该菜单。
        await target.goBack();
        await expect(target).toHaveURL(/#\/application-context$/);
        const rechecked = waitForApiResponse(target, 'application/myList');
        await target.goBack();
        expect((await rechecked).ok()).toBe(true);
        await expect(target).toHaveURL(/#\/application-context$/);
        await expect(application(target)).toContainText('operations-edge-B');
        await expect(target.locator('body')).not.toContainText(/operations-A-marker|operations-B-marker/);
        await snapshot(target, 'old-entry-after-B');
      }
      for (const path of ['/api/application/myList', '/api/globalMenu/ownButtonPermList', '/api/globalMenu/loginMenuTree']) {
        expect(events.slice(phases)).toContainEqual(expect.objectContaining({ event: 'response', path, status: 200 }));
      }
    } finally {
      membership.release();
      delayed.release();
      const path = test.info().outputPath('history.json');
      writeFileSync(path, JSON.stringify({ scenario, events, snapshots }, null, 2));
      await test.info().attach('history', { path, contentType: 'application/json' });
    }
  });
}
