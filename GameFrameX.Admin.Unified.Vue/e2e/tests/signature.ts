import { expect, type Page } from '@playwright/test';
import { expectApiSuccess, waitForApiResponse } from './api-response';
import { readField } from './admin-stack';
import { shot, userMenuButton } from './helpers';

// 从用户菜单上传签名，分别检查上传后的预览和刷新后从认证接口读回的新图片。
export async function verifySignatureUpload(page: Page, uploadedLabel: string, reloadedLabel: string) {
  await userMenuButton(page).click();
  const profile = waitForApiResponse(page, 'user/baseInfo', 'GET');
  await page.locator('.p-menu-overlay').getByText('个人中心', { exact: true }).click();
  await expect(page).toHaveURL(/#\/system\/userCenter/);
  await expectApiSuccess(await profile);

  const upload = waitForApiResponse(page, 'file/uploadSignature', 'POST', undefined, 30_000);
  const download = waitForApiResponse(page, 'file/selfSignature', 'GET');
  await page.locator('.sys-userCenter-container input[type="file"][accept=".png"]').setInputFiles('e2e/tests/fixtures/signature-source.png');
  const file: unknown = (await expectApiSuccess(await upload)).data;
  expect(readField(file, 'url')).toBe('/api/file/selfSignature');
  const image = page.locator('.image-signature img');
  const checkImage = async (pending: typeof download, label: string) => {
    const content = await pending;
    expect(content.status()).toBe(200);
    expect(content.request().headers().authorization).toMatch(/^Bearer /);
    expect(content.headers()['cache-control']).toBe('no-store');
    expect(content.headers().location).toBeUndefined();
    await expect(image).toBeVisible();
    await expect(image).toHaveAttribute('src', /^blob:/);
    await expect.poll(() => image.evaluate((element: HTMLImageElement) => element.naturalWidth)).toBeGreaterThan(0);
    await shot(page, label);
  };
  await checkImage(download, uploadedLabel);
  const previous = await image.getAttribute('src');
  const reloaded = waitForApiResponse(page, 'file/selfSignature', 'GET', undefined, 30_000);
  await page.reload();
  await checkImage(reloaded, reloadedLabel);
  expect(await image.getAttribute('src')).not.toBe(previous);
  return file;
}
