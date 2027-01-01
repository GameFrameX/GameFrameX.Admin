import { defineStore } from 'pinia';
import { ref } from 'vue';
import { getAPI } from '../utils/request';
import { Application } from '../api/application';
import { GlobalMenu } from '../api/globalMenu';
import { local } from '../utils/storage';
import { useServerStore } from './server';
import { useUserInfoStore } from './userInfo';
import { useKeepAliveNamesStore } from './keepAliveNames';
import { useTagsViewRoutesStore } from './tagsViewRoutes';
import { onApplicationAuthorizationChanged, onApplicationAccessDenied, onApplicationSessionCleared, setApplicationRequestContext } from '../utils/http/applicationContext';
import {clearApplicationMenu, getBackEndControlRoutes, installApplicationMenu, refreshApplicationRoutes} from '../router/backEnd';
import {useRoutesListStore} from './routesList';

export interface ApplicationOption {
    id: string;
    name: string;
    code?: string | null;
    isDefault?: boolean;
}

export const useApplicationStore = defineStore('application', () => {
    const applications = ref<ApplicationOption[]>([]);
    const selectedApplicationId = ref('');
    const loading = ref(false);
    const ready = ref(false);
    const loadFailed = ref(false);
    const pageEdited = ref(false);
    const revision = ref(0);
    let accountId = '';
    let operation = 0;
    let pending: Promise<void> | undefined;
    let accessCheck: Promise<void> | undefined;
    let versionNeedsCheck = false;

    async function readApplications(): Promise<ApplicationOption[]> {
        const response = await getAPI(Application).applicationMyListPost();
        return (response.data.data?.items ?? []).map(item => ({
            id: String(item.id), name: item.name ?? '', code: item.code, isDefault: item.isDefault,
        }));
    }

    function invalidate(keepServerPreference = false): void {
        versionNeedsCheck = false;
        pageEdited.value = false;
        revision.value += 1;
        selectedApplicationId.value = '';
        applications.value = [];
        ready.value = false;
        setApplicationRequestContext('');
        useServerStore().resetServers(keepServerPreference);
        useKeepAliveNamesStore().$reset();
        useTagsViewRoutesStore().tagsViewList = [];
        useRoutesListStore().routesList = [];
        useTagsViewRoutesStore().tagsViewRoutes = [];
        clearApplicationMenu();
        useUserInfoStore().userInfos.authBtnList = [];
    }

    async function loadContext(id: string, destination: 'initialize' | 'context' | 'switch', currentOperation: number): Promise<void> {
        setApplicationRequestContext(id);
        const response = await getAPI(GlobalMenu).globalMenuOwnButtonPermListGet();
        if (operation !== currentOperation) return;
        useUserInfoStore().userInfos.authBtnList = response.data.data ?? [];
        selectedApplicationId.value = id;
        if (destination !== 'initialize') {
            await refreshApplicationRoutes(destination, () => operation === currentOperation);
        }
        if (operation !== currentOperation) return;
        if (accountId) {
            if (id) local.set(`selectedApplication:${accountId}`, id);
            else local.remove(`selectedApplication:${accountId}`);
        }
        ready.value = true;
        // 选择器是独立动作；仅有邮件权限的成员不发区服列表请求。
        if (id && useUserInfoStore().userInfos.authBtnList?.includes('gameAreaEntity:page')) {
            useServerStore().setSelectionScope(accountId, id);
            await useServerStore().loadServers().catch(() => undefined);
        }
    }

    async function refresh(navigate = true): Promise<void> {
        if (pending) return pending;
        const remembered = selectedApplicationId.value || (accountId ? local.get(`selectedApplication:${accountId}`) : '');
        const currentOperation = ++operation;
        loading.value = true;
        loadFailed.value = false;
        invalidate();
        pending = (async () => {
            try {
                const visible = await readApplications();
                if (operation !== currentOperation) return;
                applications.value = visible;
                // 仅初始化且没有历史选择时使用服务端默认项。撤权或历史选择失效时不跨应用跳转。
                const id = !navigate && !remembered
                    ? visible.find(item => item.isDefault)?.id ?? ''
                    : visible.find(item => item.id === remembered)?.id ?? '';
                if (remembered && !id && accountId) {
                    useServerStore().setSelectionScope(accountId, remembered);
                    useServerStore().resetServers();
                }
                await loadContext(id, navigate ? 'context' : 'initialize', currentOperation);
            } catch (error) {
                if (operation === currentOperation) {
                    applications.value = [];
                    selectedApplicationId.value = '';
                    loadFailed.value = true;
                    setApplicationRequestContext('');
                }
                throw error;
            } finally {
                if (operation === currentOperation) {
                    loading.value = false;
                    pending = undefined;
                    resumeVersionCheck();
                }
            }
        })();
        return pending;
    }

    async function initialize(id: string): Promise<void> {
        if (accountId === id && ready.value) return;
        if (accountId !== id) reset();
        accountId = id;
        await refresh(false);
    }

    async function selectApplication(value: string | number): Promise<void> {
        const id = String(value);
        if (loading.value || id === selectedApplicationId.value) return;
        // 不信任存储、URL 或过期的下拉选项；切换前重查本人可见集合。
        const currentOperation = ++operation;
        loading.value = true;
        loadFailed.value = false;
        invalidate();
        try {
            const visible = await readApplications();
            if (operation !== currentOperation) return;
            applications.value = visible;
            const authorized = visible.some(item => item.id === id);
            await loadContext(authorized ? id : '', authorized ? 'switch' : 'context', currentOperation);
        } catch (error) {
            if (operation === currentOperation) {
                invalidate();
                loadFailed.value = true;
            }
            throw error;
        } finally {
            if (operation === currentOperation) {
                loading.value = false;
                resumeVersionCheck();
            }
        }
    }

    let routeCheck: Promise<void> | undefined;

    /** 路由守卫已卸载旧内容。三个读取属于同一轮核权，版本在途中变化时须整轮重读。 */
    function verifyRoute(): Promise<void> {
        if (routeCheck) return routeCheck;
        const currentOperation = ++operation;
        const previousId = selectedApplicationId.value;
        const previousButtons = useUserInfoStore().userInfos.authBtnList ?? [];
        let serverAccessChanged = false;
        loading.value = true;
        ready.value = false;
        loadFailed.value = false;
        useServerStore().retirePendingRead();
        setApplicationRequestContext(previousId, true);
        routeCheck = (async () => {
            try {
                do {
                    versionNeedsCheck = false;
                    const visible = await readApplications();
                    if (operation !== currentOperation) return;
                    const id = visible.some(item => item.id === selectedApplicationId.value) ? selectedApplicationId.value : '';
                    if (selectedApplicationId.value !== id) {
                        invalidate();
                        const key = `selectedApplication:${accountId}`;
                        if (accountId && local.get(key) === previousId) local.remove(key);
                    }
                    const buttons = await getAPI(GlobalMenu).globalMenuOwnButtonPermListGet();
                    if (operation !== currentOperation) return;
                    const menu = await getBackEndControlRoutes();
                    if (operation !== currentOperation) return;
                    if (versionNeedsCheck) {
                        serverAccessChanged = true;
                        continue;
                    }
                    const permissions = buttons.data.data ?? [];
                    if (permissions.length !== previousButtons.length || permissions.some(key => !previousButtons.includes(key))) {
                        useTagsViewRoutesStore().tagsViewList = [];
                        useServerStore().resetServers();
                    }
                    applications.value = visible;
                    useUserInfoStore().userInfos.authBtnList = permissions;
                    if (await installApplicationMenu(menu, true)) useTagsViewRoutesStore().tagsViewList = [];
                    if (operation !== currentOperation) return;
                    if (id && permissions.includes('gameAreaEntity:page')) {
                        useServerStore().setSelectionScope(accountId, id);
                        // 已核对同一应用、按钮与授权版本时保留已完成的区服快照。
                        // 业务页的列表请求独立于核权，迟到时仍可通过选择器切到 B。
                        await useServerStore().loadServers(serverAccessChanged);
                    }
                } while (operation === currentOperation && versionNeedsCheck);
                if (operation === currentOperation) ready.value = true;
            } catch (error) {
                if (operation === currentOperation) {
                    invalidate(true);
                    loadFailed.value = true;
                }
                throw error;
            } finally {
                if (operation === currentOperation) {
                    loading.value = false;
                    routeCheck = undefined;
                }
            }
        })();
        return routeCheck;
    }

    function reset(): void {
        operation += 1;
        pending = undefined;
        routeCheck = undefined;
        accountId = '';
        applications.value = [];
        selectedApplicationId.value = '';
        loading.value = false;
        loadFailed.value = false;
        invalidate();
    }

    async function checkAccess(force: boolean, currentOperation: number): Promise<void> {
        const id = selectedApplicationId.value;
        try {
            const visible = await readApplications();
            if (operation !== currentOperation) return;
            if (id && !visible.some(item => item.id === id)) {
                loading.value = true;
                invalidate();
                applications.value = visible;
                await loadContext('', 'context', currentOperation);
                return;
            }
            const buttons = await getAPI(GlobalMenu).globalMenuOwnButtonPermListGet();
            if (operation !== currentOperation) return;
            applications.value = visible;
            const previous = new Set(useUserInfoStore().userInfos.authBtnList ?? []);
            const permissions = buttons.data.data ?? [];
            // 记录不存在或仅当前动作被拒绝，并不等于失去整个应用。
            if (!force && previous.size === permissions.length && permissions.every(permission => previous.has(permission))) return;
            ready.value = false;
            revision.value += 1;
            setApplicationRequestContext(id, true);
            useKeepAliveNamesStore().$reset();
            useTagsViewRoutesStore().tagsViewList = [];
            useUserInfoStore().userInfos.authBtnList = permissions;
            useServerStore().resetServers();
            if (id && permissions.includes('gameAreaEntity:page')) {
                useServerStore().setSelectionScope(accountId, id);
                await useServerStore().loadServers();
            }
            await refreshApplicationRoutes('revalidate', () => operation === currentOperation);
        } catch {
            if (operation === currentOperation) {
                invalidate();
                loadFailed.value = true;
            }
        }
    }

    function resumeVersionCheck(): void {
        if (versionNeedsCheck && !accessCheck && !loading.value) void revalidateAccess(true);
    }

    async function revalidateAccess(force = false): Promise<void> {
        if (!accountId) return;
        // 版本变化可能到达于按钮读取和菜单读取之间。每轮消耗一次标记，同轮收到的后继版本另行复验。
        if (force) versionNeedsCheck = true;
        // 多个调用者等待同一轮复验以及已排队的后续版本，避免表单在路由重建之前恢复交互。
        if (routeCheck) return routeCheck;
        if (accessCheck) return accessCheck;
        if (loading.value) return;
        const currentOperation = operation;
        accessCheck = (async () => {
            try {
                do {
                    const refreshAll = versionNeedsCheck;
                    versionNeedsCheck = false;
                    await checkAccess(refreshAll, currentOperation);
                } while (operation === currentOperation && versionNeedsCheck && !loadFailed.value);
            } finally {
                accessCheck = undefined;
                if (operation === currentOperation) {
                    loading.value = false;
                    if (!loadFailed.value) ready.value = true;
                } else {
                    resumeVersionCheck();
                }
            }
        })();
        return accessCheck;
    }

    onApplicationAuthorizationChanged(() => { void revalidateAccess(true); });
    onApplicationSessionCleared(reset);
    onApplicationAccessDenied(() => { void revalidateAccess(); });

    return { pageEdited, applications, selectedApplicationId, loading, ready, loadFailed, revision, initialize, selectApplication, refresh, verifyRoute, revalidateAccess, reset };
});
