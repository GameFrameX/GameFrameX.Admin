import { test as base, type Page } from '@playwright/test';
import { anonPage } from './helpers';

export type CreateAnonymousPage = () => Promise<Page>;

// 主页面由 Playwright 回收。额外账号各自使用独立上下文，失败时也会清理。
export const test = base.extend<{ createAnonymousPage: CreateAnonymousPage }>({
  storageState: { cookies: [], origins: [] },
  createAnonymousPage: async ({ browser }, use) => {
    const pages: Page[] = [];
    try {
      await use(async () => {
        const page = await anonPage(browser);
        pages.push(page);
        return page;
      });
    } finally {
      await Promise.all(pages.map(page => page.context().close()));
    }
  },
});
