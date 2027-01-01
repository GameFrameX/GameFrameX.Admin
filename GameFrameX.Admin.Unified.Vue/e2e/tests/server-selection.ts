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

// 将已授权的区服写入当前应用地址，刷新后由路由守卫再次验证。
export async function openServerAddress(page: Page, serverId: string, applicationId: string): Promise<void> {
  const address = new URL(page.url());
  const route = new URL(address.hash.slice(1), address.origin);
  expect(route.pathname.startsWith('/application/' + applicationId + '/')).toBe(true);
  route.searchParams.set('serverId', serverId);
  address.hash = route.pathname + route.search;
  await page.goto(address.href);
  const authorized = waitForApiResponse(page, 'GameArea/Page', 'POST',
    response => response.request().headers()['x-application-id'] === applicationId);
  await page.reload();
  expect((await (await authorized).json()).code).toBe(0);
  await expect(page).toHaveURL(address.href);
}
