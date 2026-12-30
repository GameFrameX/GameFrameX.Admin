import { expect, type Page, type Response } from '@playwright/test';

// 在触发操作前注册。拒绝、导出等场景也要拿到原始响应，由调用方判断结果。
export function waitForApiResponse(
  page: Page,
  path: string,
  method = 'POST',
  matches?: (response: Response) => boolean | Promise<boolean>,
  timeout?: number,
): Promise<Response> {
  const pathname = '/api/' + path;
  return page.waitForResponse(response =>
    new URL(response.url()).pathname === pathname
    && response.request().method() === method
    && (!matches || matches(response)), { timeout },
  ).catch(error => {
    if (error instanceof Error) error.message = `${method} ${pathname} — ${error.message}`;
    throw error;
  });
}

export async function expectApiSuccess(response: Response) {
  const path = new URL(response.url()).pathname;
  expect(response.status(), path).toBe(200);
  const envelope = await response.json();
  expect(envelope.code, path).toBe(0);
  return envelope;
}
