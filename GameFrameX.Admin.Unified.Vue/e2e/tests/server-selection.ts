import { waitForApiResponse } from './api-response';
import { expect, type Locator, type Page } from '@playwright/test';

export function pageServerSelector(page: Page): Locator {
  return page.locator('.content-inner .server-selector:visible');
}

export async function selectServerOption(page: Page, selector: Locator, name?: string): Promise<string> {
  const control = selector.getByRole('combobox', { name: '选择区服', exact: true });
  await expect(control).toBeEnabled();
  await control.click();
  const option = name ? page.getByRole('option', { name, exact: true }) : page.getByRole('option').first();
  await expect(option).toBeVisible();
  const selectedName = (await option.innerText()).trim();
  await option.click();
  await expect(control).toContainText(selectedName);
  return selectedName;
}

// 模拟上线前已保存的偏好，刷新后由产品重新按账号、应用和授权区服校验。
export async function restoreServerPreference(page: Page, serverId: string, applicationId: string): Promise<string> {
  const key = await page.evaluate(({ serverId, applicationId }) => {
    const keys = Object.keys(localStorage).filter(key =>
      key.includes(':selectedApplication:') && JSON.parse(localStorage.getItem(key)!) === applicationId);
    if (keys.length !== 1) throw new Error('需要唯一的当前测试账号和应用');
    const key = keys[0].replace(':selectedApplication:', ':selectedServerId:') + ':' + applicationId;
    localStorage.setItem(key, JSON.stringify(serverId));
    return key;
  }, { serverId, applicationId });
  const authorized = waitForApiResponse(page, 'GameArea/Page', 'POST',
    response => response.request().headers()['x-application-id'] === applicationId);
  await page.reload();
  expect((await (await authorized).json()).code).toBe(0);
  return key;
}
