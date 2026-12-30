import { verifySignatureUpload } from './signature';
import { expect } from '@playwright/test';
import { test } from './anonymous';
import { signIn } from './helpers';
import {readField} from './admin-stack';

// 独立环境的真实登录、上传、受认证内容流及本地匿名拒绝。
for (const identity of ['admin', 'superadmin'] as const) {
test(`${identity} 本人签名经认证 Blob 展示，上传与重载不暴露匿名静态内容`, async ({page, playwright}) => {
  const api = process.env.E2E_ADMIN_API_URL!;
  expect(api).toMatch(/^http:\/\/127\.0\.0\.1:\d+$/);
  await signIn(page, identity === 'admin' ? process.env.E2E_ACCOUNT! : process.env.E2E_SUPERADMIN_ACCOUNT!, identity === 'admin' ? process.env.E2E_PASSWORD! : process.env.E2E_SUPERADMIN_PASSWORD!, 'application');
  const file = await verifySignatureUpload(page, 'private-signature-upload', 'private-signature-reload');
  const anonymous = await playwright.request.newContext();
  try {
    expect((await anonymous.get(`${api}/api/file/selfSignature`)).status()).toBe(401);
    expect((await anonymous.get(`${api}/Upload/Signature/${readField(file, 'name')}`)).status()).toBe(404);
  } finally {
    await anonymous.dispose();
  }
});
}
