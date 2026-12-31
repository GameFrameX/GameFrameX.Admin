import {beforeEach, expect, test, vi} from 'vitest';
import {auth, hasAnyAuth} from './authFunction';
const {user} = vi.hoisted(() => ({user: {isSuperAdmin: true, userInfos: {authBtnList: [] as string[]}}}));
vi.mock('../stores/userInfo', () => ({useUserInfoStore: () => user}));
beforeEach(() => { user.userInfos.authBtnList = []; });

test('平台超管也必须具有当前应用的独立动作，订单只读不允许导出或发货', () => {
    user.userInfos.authBtnList = ['gamePlayerOrder:page'];
    expect(auth('gamePlayerOrder:page')).toBe(true);
    expect(auth('gamePlayerOrder:export')).toBe(false);
    const deniedDeliveryAction = 'gamePlayerOrderFulfillment:deliver';
    expect(hasAnyAuth('gamePlayerOrder:export', deniedDeliveryAction)).toBe(false);
    user.userInfos.authBtnList = ['gamePlayerOrder:export'];
    expect(auth('gamePlayerOrder:export')).toBe(true);
    expect(auth(deniedDeliveryAction)).toBe(false);
    user.userInfos.authBtnList = [];
    expect(auth('gamePlayerOrder:page')).toBe(false);
});
