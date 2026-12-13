import { defineStore } from 'pinia';
import { ref } from 'vue';
import { getAPI } from '../utils/axiosUtils';
import { Application } from '../api/application';
import { GlobalMenu } from '../api/globalMenu';
import { local } from '../utils/storage';
import { useServerStore } from './server';
import { useUserInfoStore } from './userInfo';
import { useKeepAliveNamesStore } from './keepAliveNames';
import { useTagsViewRoutesStore } from './tagsViewRoutes';
import { onApplicationAuthorizationChanged, onApplicationAccessDenied, onApplicationSessionCleared, setApplicationRequestContext } from '../utils/http/applicationContext';
import {refreshApplicationRoutes} from '../router/backEnd';
import {useRoutesListStore} from './routesList';

export interface ApplicationOption {
    id: string;
    name: string;
    code?: string | null;
}

export const useApplicationStore = defineStore('application', () => {
    const applications = ref<ApplicationOption[]>([]);
    const selectedApplicationId = ref('');
    const loading = ref(false);
    const ready = ref(false);
    const loadFailed = ref(false);
    const revision = ref(0);
    let accountId = '';
    let operation = 0;
    let pending: Promise<void> | undefined;
    let accessCheck: Promise<void> | undefined;
    let versionNeedsCheck = false;

    function invalidate(): void {
        versionNeedsCheck = false;
        revision.value += 1;
        selectedApplicationId.value = '';
        applications.value = [];
        ready.value = false;
        setApplicationRequestContext('');
        useServerStore().resetServers();
        useKeepAliveNamesStore().$reset();
        useTagsViewRoutesStore().tagsViewList = [];
        useRoutesListStore().routesList = [];
        useUserInfoStore().userInfos.authBtnList = [];
    }

    async function loadContext(id: string, navigate: boolean, currentOperation: number): Promise<void> {
        setApplicationRequestContext(id);
        const response = await getAPI(GlobalMenu).globalMenuOwnButtonPermListGet();
        if (operation !== currentOperation) return;
        useUserInfoStore().userInfos.authBtnList = response.data.data ?? [];
        selectedApplicationId.value = id;
        if (navigate) {
            await refreshApplicationRoutes();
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
                const response = await getAPI(Application).applicationMyListPost();
                if (operation !== currentOperation) return;
                applications.value = (response.data.data?.items ?? []).map(item => ({
                    id: String(item.id), name: item.name ?? '', code: item.code,
                }));
                const id = applications.value.some(item => item.id === remembered) ? remembered : '';
                await loadContext(id, navigate, currentOperation);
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
        invalidate();
        try {
            const response = await getAPI(Application).applicationMyListPost();
            if (operation !== currentOperation) return;
            applications.value = (response.data.data?.items ?? []).map(item => ({ id: String(item.id), name: item.name ?? '', code: item.code }));
            await loadContext(applications.value.some(item => item.id === id) ? id : '', true, currentOperation);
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

    function reset(): void {
        operation += 1;
        pending = undefined;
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
            const response = await getAPI(Application).applicationMyListPost();
            if (operation !== currentOperation) return;
            const visible = (response.data.data?.items ?? []).map(item => ({id: String(item.id), name: item.name ?? '', code: item.code}));
            if (id && !visible.some(item => item.id === id)) {
                loading.value = true;
                invalidate();
                applications.value = visible;
                await loadContext('', true, currentOperation);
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
            await refreshApplicationRoutes(true);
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

    return { applications, selectedApplicationId, loading, ready, loadFailed, revision, initialize, selectApplication, refresh, revalidateAccess, reset };
});
