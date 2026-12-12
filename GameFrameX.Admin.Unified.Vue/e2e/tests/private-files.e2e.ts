import {test, expect} from '@playwright/test';
import {shot, userMenuButton} from './helpers';
import {readField} from './admin-stack';

// 独立环境的真实登录、上传、受认证内容流及本地匿名拒绝。
test.use({storageState: {cookies: [], origins: []}});
for (const identity of ['admin', 'superadmin'] as const) {
test(`${identity} 本人签名经认证 Blob 展示，上传与重载不暴露匿名静态内容`, async ({page, playwright}) => {
  const api = process.env.E2E_ADMIN_API_URL!;
  expect(api).toMatch(/^http:\/\/127\.0\.0\.1:\d+$/);
  await page.goto('/#/login');
  await page.locator('#login-account').fill(identity === 'admin' ? process.env.E2E_ACCOUNT! : process.env.E2E_SUPERADMIN_ACCOUNT!);
  await page.locator('#login-password').fill(identity === 'admin' ? process.env.E2E_PASSWORD! : process.env.E2E_SUPERADMIN_PASSWORD!);
  const login = page.waitForResponse(response => /\/api\/systemAuth\/login$/i.test(response.url()) && response.request().method() === 'POST');
  await page.locator('.login-submit').click();
  expect((await (await login).json()).code).toBe(0);
  await userMenuButton(page).click();
  await page.locator('.p-menu-overlay').getByText('个人中心', {exact: true}).click();
  await page.waitForURL(/#\/system\/userCenter/);
  const upload = page.waitForResponse(response => /\/api\/file\/uploadSignature$/i.test(response.url()) && response.request().method() === 'POST');
  const download = page.waitForResponse(response => /\/api\/file\/selfSignature$/i.test(response.url()));
  await page.locator('.sys-userCenter-container input[type="file"][accept=".png"]').setInputFiles('e2e/tests/fixtures/signature-source.png');
  const uploaded = await upload;
  expect(uploaded.ok(), await uploaded.text()).toBe(true);
  const file = (await uploaded.json()).data;
  expect(readField(file, 'url')).toBe('/api/file/selfSignature');
  const content = await download;
  expect(content.status()).toBe(200);
  expect(content.request().headers().authorization).toMatch(/^Bearer /);
  expect(content.headers()['cache-control']).toBe('no-store');
  expect(content.headers().location).toBeUndefined();
  const image = page.locator('.image-signature img');
  await expect(image).toHaveAttribute('src', /^blob:/);
  await expect.poll(() => image.evaluate((img: HTMLImageElement) => img.naturalWidth)).toBeGreaterThan(0);
  await shot(page, 'private-signature-upload');
  const oldBlob = await image.getAttribute('src');
  const loaded = page.waitForResponse(response => /\/api\/file\/selfSignature$/i.test(response.url()));
  await page.reload();
  expect((await loaded).status()).toBe(200);
  await expect(image).toHaveAttribute('src', /^blob:/);
  await expect.poll(() => image.evaluate((img: HTMLImageElement) => img.naturalWidth)).toBeGreaterThan(0);
  expect(await image.getAttribute('src')).not.toBe(oldBlob);
  await shot(page, 'private-signature-reload');
  const anonymous = await playwright.request.newContext();
  try {
    expect((await anonymous.get(`${api}/api/file/selfSignature`)).status()).toBe(401);
    expect((await anonymous.get(`${api}/Upload/Signature/${readField(file, 'name')}`)).status()).toBe(404);
  } finally {
    await anonymous.dispose();
  }
});
}
