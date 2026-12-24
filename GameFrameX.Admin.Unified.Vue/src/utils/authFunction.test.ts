import {beforeEach, expect, test, vi} from 'vitest';
import {auth, hasAnyAuth} from './authFunction';
const {user} = vi.hoisted(() => ({user: {isSuperAdmin: true, userInfos: {authBtnList: [] as string[]}}}));
vi.mock('../stores/userInfo', () => ({useUserInfoStore: () => user}));
beforeEach(() => { user.userInfos.authBtnList = []; });

test('平台超管也必须具有当前应用的独立动作，订单只读不允许导出或发货', () => {
    user.userInfos.authBtnList = ['gameOrderEntity:page'];
    expect(auth('gameOrderEntity:page')).toBe(true);
    expect(auth('gameOrderEntity:export')).toBe(false);
    const deniedDeliveryAction = 'gameOrderFulfillment:deliver';
    expect(hasAnyAuth('gameOrderEntity:export', deniedDeliveryAction)).toBe(false);
    user.userInfos.authBtnList = ['gameOrderEntity:export'];
    expect(auth('gameOrderEntity:export')).toBe(true);
    expect(auth(deniedDeliveryAction)).toBe(false);
    user.userInfos.authBtnList = [];
    expect(auth('gameOrderEntity:page')).toBe(false);
});
