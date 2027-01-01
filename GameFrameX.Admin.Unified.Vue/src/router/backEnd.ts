import {RouteRecordRaw} from 'vue-router';
import pinia from '../stores/index';
import {useUserInfoStore} from '../stores/userInfo';

import {session} from '../utils/storage';
import {nextLoading} from '../utils/loading';
import {dynamicRoutes, NOT_FOUND_AND_NO_POWER} from './route';
import {formatTwoStageRoutes, formatFlatteningRoutes, router} from './index';
import {useRoutesListStore} from '../stores/routesList';
import {useTagsViewRoutesStore} from '../stores/tagsViewRoutes';

import {getAPI} from '../utils/request';
import {GlobalMenu} from '../api/globalMenu';
import type {MenuResponse} from '../api/globalMenu/types';
import {applicationContextPath, applicationDestination} from './applicationPath';
import ApplicationEmpty from '../views/platform/application/context/ApplicationEmpty.vue';

const applicationContextRoute: RouteRecordRaw = {
    path: applicationContextPath, name: 'applicationContext', component: ApplicationEmpty,
    meta: {title: 'message.menu.applicationManagement', isHide: true, isKeepAlive: false},
};

export async function navigateApplication(id: string) {
    const target = applicationDestination(router.currentRoute.value.path, id);
    if (id) await router.push(target);
    else await router.replace(target);
}

export async function refreshApplicationRoutes(id: string, isCurrent: () => boolean): Promise<void> {
    const current = router.currentRoute.value;
    const menu = await getBackEndControlRoutes();
    if (!isCurrent()) return;
    await installApplicationMenu(menu, id);
    if (!isCurrent()) return;
    if (router.resolve(current.path).name !== current.name) await navigateApplication('');
    else if (current.query.serverId !== undefined) await router.replace({path: current.path, query: current.query, hash: current.hash, force: true});
}

let installedMenu = '';

export function clearApplicationMenu(): void {
    installedMenu = '';
    for (const route of dynamicRoutes) if (route.name && router.hasRoute(route.name)) router.removeRoute(route.name);
    dynamicRoutes[0].children = [];
    for (const route of NOT_FOUND_AND_NO_POWER) if (!router.hasRoute(route.name)) router.addRoute(route);
}

/** 单独更新匹配器，允许路由守卫在提交目标导航之前核对最新菜单。 */
export async function installApplicationMenu(routes: Awaited<ReturnType<typeof getBackEndControlRoutes>>, id: string, onlyIfChanged = false) {
    const signature = JSON.stringify([id, routes]);
    if (onlyIfChanged && signature === installedMenu) return false;
    installedMenu = signature;
    dynamicRoutes[0].children = [...backEndComponent(routes, id), applicationContextRoute];
    for (const route of dynamicRoutes) if (route.name && router.hasRoute(route.name)) router.removeRoute(route.name);
    await setAddRoute();
    await setFilterMenuAndCacheTagsViewRoutes();
    return true;
}

// 后端控制路由

/**
 * 获取目录下的 .vue、.tsx 全部文件
 * @method import.meta.glob
 * @link 参考：https://cn.vitejs.dev/guide/features.html#json
 */
const layouModules: any = import.meta.glob('../layout/routerView/*.{vue,tsx}');
const viewsModules: any = import.meta.glob('../views/**/*.{vue,tsx}');
const dynamicViewsModules: Record<string, Function> = Object.assign({}, {...layouModules}, {...viewsModules});

/**
 * 后端控制路由：初始化方法，防止刷新时路由丢失
 * @method nextLoading 界面 loading 动画开始执行
 * @method useUserInfoStore().setUserInfos() 触发初始化用户信息 pinia
 * @method setAddRoute 添加动态路由
 * @method setFilterMenuAndCacheTagsViewRoutes 设置路由到 pinia routesList 中（已处理成多级嵌套路由）及缓存多级嵌套数组处理后的一维数组
 */
export async function initBackEndControlRoutes() {
    // 界面 loading 动画开始执行
    if (window.nextLoading === undefined) nextLoading.start();
    // 无 token 停止执行下一步
    if (!session.get('token')) return false;
    // 触发初始化用户信息 pinia
    // https://gitee.com/lyt-top/vue-next-admin/issues/I5F1HP
    await useUserInfoStore().setUserInfos();
    await useUserInfoStore().setConstList();
    await useUserInfoStore().setDictList();
}

export async function setFilterMenuAndCacheTagsViewRoutes() {
    const storesRoutesList = useRoutesListStore(pinia);
    storesRoutesList.setRoutesList(dynamicRoutes[0].children as any);
    setCacheTagsViewRoutes();
}

/**
 * 缓存多级嵌套数组处理后的一维数组
 * @description 用于 tagsView、菜单搜索中：未过滤隐藏的(isHide)
 */
export function setCacheTagsViewRoutes() {
    const storesTagsView = useTagsViewRoutesStore(pinia);
    storesTagsView.setTagsViewRoutes(formatTwoStageRoutes(formatFlatteningRoutes(dynamicRoutes))[0].children);
}

/**
 * 处理路由格式及添加捕获所有路由或 404 Not found 路由
 * @description 替换 dynamicRoutes（src/router/route）第一个顶级 children 的路由
 * @returns 返回替换后的路由数组
 */
export function setFilterRouteEnd() {
    let filterRouteEnd: any = formatTwoStageRoutes(formatFlatteningRoutes(dynamicRoutes));
    // NOT_FOUND_AND_NO_POWER 防止 404、401 不在 layout 布局中，不设置的话，404、401 界面将全屏显示
    // 关联问题 No match found for location with path 'xxx'
    filterRouteEnd[0].children = [...filterRouteEnd[0].children, ...NOT_FOUND_AND_NO_POWER];
    return filterRouteEnd;
}

/**
 * 添加动态路由
 * @method router.addRoute
 * @description 此处循环为 dynamicRoutes（src/router/route）第一个顶级 children 的路由一维数组，非多级嵌套
 * @link 参考：https://next.router.vuejs.org/zh/api/#addroute
 */
export async function setAddRoute() {
    await setFilterRouteEnd().forEach((route: RouteRecordRaw) => {
        router.addRoute(route);
    });
}

/**
 * 请求后端路由菜单接口
 * @description isRequestRoutes 为 true，则开启后端控制路由
 * @returns 返回后端路由菜单数据
 */
export async function getBackEndControlRoutes() {
    const res = await getAPI(GlobalMenu).globalMenuLoginMenuTreeGet();
    return res.data.data ?? [];
}

/**
 * 重新请求后端路由菜单接口
 * @description 用于菜单管理界面刷新菜单（未进行测试）
 * @description 路径：/src/views/platform/system/menu/component/EditMenu.vue
 */
export async function setBackEndControlRefreshRoutes() {
    await getBackEndControlRoutes();
}

/**
 * 后端路由 component 转换
 * @param routes 后端返回的路由表数组
 * @returns 返回处理成函数后的 component
 */
export function backEndComponent(routes: MenuResponse[], id: string): any[] {
    return routes.flatMap(item => {
        // 旧库或自定义菜单未迁移时拒绝注册无作用域页面。
        if (!item.path?.startsWith('/platform/') && !item.path?.startsWith('/application/:applicationId/')) return [];
        // 两个混合作用域页面沿用同一组件，平台入口只取得平台动作。
        const shared = item.path === '/platform/system/file' || item.path === '/platform/system/job';
        const template = shared && id ? item.path.replace('/platform/', '/application/:applicationId/') : item.path;
        if (!id && template.startsWith('/application/')) return [];
        const path = template.replace(':applicationId', id);
        const children = item.children ? backEndComponent(item.children, id) : [];
        if (!children.length && (!item.component || item.component === 'Layout')) return [];
        const component = item.component && item.component !== 'Layout'
            ? dynamicImport(dynamicViewsModules, item.component) : undefined;
        return [{...item, path, redirect: item.redirect?.replace(':applicationId', id), component, children}];
    });
}

export function dynamicImport(modules: Record<string, Function>, component: string) {
    const key = component.startsWith('/') ? '../views' + component : '../' + component;
    return modules[key + '.vue'] ?? modules[key + '.tsx'];
}
