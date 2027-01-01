import {beforeEach, describe, expect, it, vi} from 'vitest';
import {createPinia, setActivePinia} from 'pinia';
import {getBackEndControlRoutes, navigateApplication, refreshApplicationRoutes} from '../router/backEnd';
import {useApplicationStore} from './application';
import {useServerStore} from './server';
import {useTagsViewRoutesStore} from './tagsViewRoutes';
import {local} from '../utils/storage';

const {myList, buttons, user} = vi.hoisted(() => ({
    myList: vi.fn(), buttons: vi.fn(), user: {userInfos: {authBtnList: [] as string[]}},
}));
vi.mock('../api/application', () => ({Application: class Application {}}));
vi.mock('../api/globalMenu', () => ({GlobalMenu: class GlobalMenu {}}));
vi.mock('../utils/request', () => ({getAPI: () => ({applicationMyListPost: myList, globalMenuOwnButtonPermListGet: buttons})}));
vi.mock('./userInfo', () => ({useUserInfoStore: () => user}));
vi.mock('../router/backEnd', () => ({clearApplicationMenu: vi.fn(), navigateApplication: vi.fn(), refreshApplicationRoutes: vi.fn(), getBackEndControlRoutes: vi.fn(async () => []), installApplicationMenu: vi.fn()}));
vi.mock('../api/gameArea', () => ({gameAreaPagePost: vi.fn(async () => ({data: {data: {items: []}}}))}));

beforeEach(() => {
    setActivePinia(createPinia());
    const stored = new Map<string, string>();
    vi.stubGlobal('localStorage', {
        getItem: (key: string) => stored.get(key) ?? null,
        setItem: (key: string, value: string) => stored.set(key, value),
        removeItem: (key: string) => stored.delete(key),
    });
    vi.clearAllMocks();
    buttons.mockResolvedValue({data: {data: ['gamePlayerOrder:page']}});
    myList.mockResolvedValue({data: {data: {items: [{id: 101, name: 'A'}, {id: 202, name: 'B'}], total: 2}}});
});

describe('application context', () => {
    it('only uses defaults at the root and never restores a shared selection', async () => {
        const store = useApplicationStore();
        store.initialize('alice');
        local.set('selectedApplication:alice', '101');
        const id = '9223372036854775806';
        myList.mockResolvedValue({data: {data: {items: [{id: '101'}, {id, isDefault: true}]}}});
        await store.verifyRoute(undefined);
        expect(store.selectedApplicationId).toBe(id);
        await store.verifyRoute('');
        expect(store.selectedApplicationId).toBe('');
        await store.verifyRoute('101');
        expect(store.selectedApplicationId).toBe('101');
        await store.verifyRoute('999');
        expect(store.selectedApplicationId).toBe('');
    });

    it('delegates selection to the router without changing request scope', async () => {
        const store = useApplicationStore();
        store.initialize('alice');
        await store.selectApplication('202');
        expect(navigateApplication).toHaveBeenCalledWith('202');
        expect(store.selectedApplicationId).toBe('');
    });

    it('clears server, detail tags and cached actions on revocation while retaining the other authorized application', async () => {
        const store = useApplicationStore();
        await store.initialize('alice');
        await store.verifyRoute('202');
        useServerStore().servers = [{id: '301', name: 'B server', serverStatus: 0}];
        useServerStore().selectServer('301');
        useTagsViewRoutesStore().tagsViewList = [{path: '/orders', query: {id: 'private-B'}}] as never;
        myList.mockResolvedValue({data: {data: {items: [{id: 101, name: 'A'}], total: 1}}});
        buttons.mockResolvedValue({data: {data: ['application:add']}});
        await store.revalidateAccess();
        expect(store.selectedApplicationId).toBe('');
        expect(navigateApplication).toHaveBeenCalledWith('');
        expect(useServerStore().selectedServerId).toBe('');
        expect(useServerStore().servers).toEqual([]);
        expect(useTagsViewRoutesStore().tagsViewList).toEqual([]);
        expect(user.userInfos.authBtnList).toEqual([]);
    });

    it('requires successful membership, buttons and menu before making a route ready', async () => {
        const store = useApplicationStore();
        await store.initialize('alice');
        let release!: () => void;
        const menu = new Promise<void>(resolve => { release = resolve; });
        vi.mocked(getBackEndControlRoutes).mockImplementationOnce(async () => { await menu; return []; });
        const check = store.verifyRoute('101');
        expect(store.ready).toBe(false);
        expect(store.loading).toBe(true);
        await vi.waitFor(() => expect(getBackEndControlRoutes).toHaveBeenCalled());
        expect(store.ready).toBe(false);
        release();
        await check;
        expect(store.ready).toBe(true);
        expect(store.selectedApplicationId).toBe('101');
    });

    it('discards the context when the route menu cannot be verified', async () => {
        const store = useApplicationStore();
        await store.initialize('alice');
        vi.mocked(getBackEndControlRoutes).mockRejectedValueOnce(new Error('unavailable'));
        await expect(store.verifyRoute('101')).rejects.toThrow('unavailable');
        expect(store.loadFailed).toBe(true);
        expect(store.ready).toBe(false);
        expect(store.selectedApplicationId).toBe('');
        expect(user.userInfos.authBtnList).toEqual([]);
    });

    it('requests page retention only for a verified switch and resets the previous draft', async () => {
        const store = useApplicationStore();
        await store.initialize('alice');
        await store.verifyRoute('101');
        store.pageEdited = true;
        await store.verifyRoute('202');
        expect(store.selectedApplicationId).toBe('202');
        expect(store.pageEdited).toBe(false);
        await store.revalidateAccess(true);
        expect(refreshApplicationRoutes).toHaveBeenLastCalledWith('202', expect.any(Function));
    });

    it('rejects a stale selector option after its membership disappeared', async () => {
        const store = useApplicationStore();
        await store.initialize('alice');
        myList.mockResolvedValue({data: {data: {items: [{id: 202, name: 'B'}], total: 1}}});
        await store.verifyRoute('101');
        expect(store.selectedApplicationId).toBe('');
        expect(store.applications.map(item => item.id)).toEqual(['202']);
    });

    it('keeps a legitimate member on the current page after a missing-record refusal with unchanged permissions', async () => {
        const store = useApplicationStore();
        await store.initialize('alice');
        await store.verifyRoute('101');
        const revision = store.revision;
        useServerStore().servers = [{id: '301', name: 'A server', serverStatus: 0}];
        useServerStore().selectServer('301');
        useTagsViewRoutesStore().tagsViewList = [{path: '/orders'}] as never;
        await store.revalidateAccess();
        expect(store.selectedApplicationId).toBe('101');
        expect(store.revision).toBe(revision);
        expect(useServerStore().selectedServerId).toBe('301');
        expect(useTagsViewRoutesStore().tagsViewList).toEqual([{path: '/orders'}]);
    });

    it('keeps callers waiting for a queued authorization refresh', async () => {
        const store = useApplicationStore();
        await store.initialize('alice');
        let release!: () => void;
        const gate = new Promise<void>(resolve => { release = resolve; });
        buttons.mockImplementationOnce(async () => {
            await gate;
            return {data: {data: []}};
        });
        const first = store.revalidateAccess(true);
        let finished = false;
        const second = store.revalidateAccess(true).then(() => { finished = true; });
        await Promise.resolve();
        await Promise.resolve();
        expect(finished).toBe(false);
        release();
        await Promise.all([first, second]);
        expect(finished).toBe(true);
        expect(store.ready).toBe(true);
    });

    it('removes revoked actions while retaining the still-authorized application', async () => {
        const store = useApplicationStore();
        await store.initialize('alice');
        await store.verifyRoute('101');
        const revision = store.revision;
        buttons.mockResolvedValue({data: {data: []}});
        await store.revalidateAccess();
        expect(store.selectedApplicationId).toBe('101');
        expect(store.revision).toBeGreaterThan(revision);
        expect(user.userInfos.authBtnList).toEqual([]);
        expect(store.ready).toBe(true);
    });
});
