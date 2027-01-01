import {beforeEach, expect, test, vi} from 'vitest';
import type {Router} from 'vue-router';
import {completeSignIn} from './loginSuccess';

const {calls, resetServers, push, setLocal, setSession, clearTokens} = vi.hoisted(() => {
  const calls: string[] = [];
  return {
    calls,
    resetServers: vi.fn(() => { calls.push('reset'); }),
    push: vi.fn(async () => { calls.push('navigate'); }),
    setLocal: vi.fn(() => { calls.push('token'); }),
    setSession: vi.fn(),
    clearTokens: vi.fn(),
  };
});
vi.mock('../../../../stores/application', () => ({useApplicationStore: () => ({reset: resetServers})}));
vi.mock('../../../../utils/storage', () => ({local: {set: setLocal}, session: {set: setSession}}));
vi.mock('../../../../utils/request', () => ({ACCESS_TOKEN_KEY: 'access-token', clearTokens}));
vi.mock('../../../../utils/message', () => ({showSuccess: vi.fn(), showWarning: vi.fn()}));
vi.mock('../../../../utils/formatTime', () => ({formatAxis: () => 'morning'}));
vi.mock('../../../../utils/loading', () => ({nextLoading: {start: vi.fn()}}));
vi.mock('../../../../i18n/index', () => ({t: (key: string) => key}));

beforeEach(() => {
  vi.clearAllMocks();
  calls.length = 0;
});

test.each([
  ['/application/101/dashboard/home?serverId=10', '/application/101/dashboard/home?serverId=10'],
  ['/platform/system/applications', '/platform/system/applications'],
  ['//example.org', '/'],
  [undefined, '/'],
])('登录后通过守卫恢复合法站内目标 %s', async (redirect, destination) => {
  await completeSignIn('new-token', {replace: push, currentRoute: {value: {query: {redirect}}}} as unknown as Router);
  expect(resetServers).toHaveBeenCalledTimes(1);
  expect(calls).toEqual(['reset', 'token', 'navigate']);
  expect(push).toHaveBeenCalledWith(destination);
});
