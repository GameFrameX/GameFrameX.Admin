import { defineStore } from 'pinia';
import { ref } from 'vue';
import { getAPI } from '../utils/request';
import { Application } from '../api/application';
import { GlobalMenu } from '../api/globalMenu';
import { useServerStore } from './server';
import { useUserInfoStore } from './userInfo';
import { useKeepAliveNamesStore } from './keepAliveNames';
import { useTagsViewRoutesStore } from './tagsViewRoutes';
import { onApplicationAuthorizationChanged, onApplicationAccessDenied, onApplicationSessionCleared, setApplicationRequestContext } from '../utils/http/applicationContext';
import {clearApplicationMenu, getBackEndControlRoutes, installApplicationMenu, navigateApplication, refreshApplicationRoutes} from '../router/backEnd';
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
    let accessCheck: Promise<void> | undefined;
    let versionNeedsCheck = false;

    async function readApplications(): Promise<ApplicationOption[]> {
        const response = await getAPI(Application).applicationMyListPost();
        return (response.data.data?.items ?? []).map(item => ({
            id: String(item.id), name: item.name ?? '', code: item.code, isDefault: item.isDefault,
        }));
    }

    function invalidate(): void {
        versionNeedsCheck = false;
        pageEdited.value = false;
        revision.value += 1;
        selectedApplicationId.value = '';
        applications.value = [];
        ready.value = false;
        setApplicationRequestContext('');
        useServerStore().resetServers();
        useKeepAliveNamesStore().$reset();
        useTagsViewRoutesStore().tagsViewList = [];
        useRoutesListStore().routesList = [];
        useTagsViewRoutesStore().tagsViewRoutes = [];
        clearApplicationMenu();
        useUserInfoStore().userInfos.authBtnList = [];
    }

    function initialize(id: string): void {
        if (accountId !== id) reset();
        accountId = id;
    }

    async function selectApplication(value: string | number): Promise<void> {
        const id = String(value);
        if (!loading.value && id !== selectedApplicationId.value) await navigateApplication(id);
    }

    async function refresh(): Promise<void> {
        const previous = selectedApplicationId.value;
        await verifyRoute(previous);
        if (previous && !selectedApplicationId.value) await navigateApplication('');
    }

    let routeCheck: Promise<void> | undefined;
    let routeTarget: string | undefined;

    /** 路由守卫已卸载旧内容。三个读取属于同一轮核权，版本在途中变化时须整轮重读。 */
    function verifyRoute(requestedId: string | undefined): Promise<void> {
        if (routeCheck && routeTarget === requestedId) return routeCheck;
        routeTarget = requestedId;
        if (requestedId !== selectedApplicationId.value) invalidate();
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
                    // 只有根入口可选用默认应用；平台页、无效链接及已撤权链接均不回退到其他应用。
                    const id = requestedId === undefined
                        ? (visible.length === 1 ? visible[0].id : visible.find(item => item.isDefault)?.id ?? '')
                        : visible.find(item => item.id === requestedId)?.id ?? '';
                    if (id !== selectedApplicationId.value) {
                        if (selectedApplicationId.value) invalidate();
                        setApplicationRequestContext(id);
                        selectedApplicationId.value = id;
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
                    if (await installApplicationMenu(menu, id, true)) useTagsViewRoutesStore().tagsViewList = [];
                    if (operation !== currentOperation) return;
                    if (id && permissions.includes('gameAreaEntity:page')) {
                        // 已核对同一应用、按钮与授权版本时保留已完成的区服快照。
                        // 业务页的列表请求独立于核权，迟到时仍可通过选择器切到 B。
                        await useServerStore().loadServers(serverAccessChanged);
                    }
                } while (operation === currentOperation && versionNeedsCheck);
                if (operation === currentOperation) ready.value = true;
            } catch (error) {
                if (operation === currentOperation) {
                    invalidate();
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
                invalidate();
                await navigateApplication('');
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
                await useServerStore().loadServers();
            }
            await refreshApplicationRoutes(id, () => operation === currentOperation);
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
