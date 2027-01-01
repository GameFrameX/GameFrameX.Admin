import { waitForApiResponse } from './api-response';
import { shot } from './helpers';
import { expect } from '@playwright/test';
import { test } from './anonymous';

// 登录失败路径：错误密码 → 停留在登录页，登录按钮 loading 态清除（响应已被应用处理）
const ACCOUNT = process.env.E2E_ACCOUNT ?? 'admin';
const WRONG_PASSWORD = process.env.E2E_WRONG_PASSWORD ?? 'wrong-password';

test('错误密码登录失败并停留在登录页', async ({ page }) => {
  // 登录失败路径需要匿名上下文，不能带 admin 会话态
  await page.goto('/#/login');

  await page.locator('#login-account').fill(ACCOUNT);
  await page.locator('#login-password').fill(WRONG_PASSWORD);

  const pending = waitForApiResponse(page, 'SystemAuth/Login');
  await page.locator('.login-submit').click();
  const response = await pending;
  expect(response.status()).toBe(400);
  const envelope = await response.json();
  expect(envelope.code).toBe(60100001);
  expect(envelope.message).toBe('账号或密码错误');
  expect(envelope.data ?? null).toBeNull();
  await expect(page.getByText('账号或密码错误', { exact: true }).first()).toBeVisible();
  await shot(page, 'login-business-error');
  // loading 态（disabled）清除 = 登录响应已被处理（失败路径返回，不导航）
  await expect(page.locator('.login-submit')).toBeEnabled();
  // 仍在登录页且表单可用（未发生成功跳转）
  const url = page.url();
  if (!url.includes('/#/login')) {
    throw new Error(`错误密码不应登录成功，当前 URL: ${url}`);
  }
  await expect(page.locator('#login-account')).toBeVisible();

});
