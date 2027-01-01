import {RouteRecordRaw} from 'vue-router';
import pinia from '../stores/index';
import {useUserInfoStore} from '../stores/userInfo';

import {session} from '../utils/storage';
import {nextLoading} from '../utils/loading';
import {dynamicRoutes, NOT_FOUND_AND_NO_POWER} from './route';
import {formatTwoStageRoutes, formatFlatteningRoutes, replaceApplicationPage, router} from './index';
import {useRoutesListStore} from '../stores/routesList';
import {useTagsViewRoutesStore} from '../stores/tagsViewRoutes';

import {getAPI} from '../utils/request';
import {GlobalMenu} from '../api/globalMenu';
import ApplicationEmpty from '../components/application-selector/ApplicationEmpty.vue';

const applicationContextRoute: RouteRecordRaw = {
    path: '/application-context', name: 'applicationContext', component: ApplicationEmpty,
    meta: {title: 'message.menu.applicationManagement', isHide: true, isKeepAlive: false},
};

export async function refreshApplicationRoutes(destination: 'context' | 'switch' | 'revalidate', isCurrent = () => true): Promise<void> {
    const current = router.currentRoute.value;
    const menu = await getBackEndControlRoutes();
    if (!isCurrent()) return;
    await installApplicationMenu(menu);
    if (!isCurrent()) return;
    if (destination === 'revalidate' && current.name && router.hasRoute(current.name)) return;
    // 仅复用新菜单仍匹配的静态页面。查询参数、锚点和动态路径可能指向旧应用的对象。
    const target = router.resolve(current.path);
    if (destination === 'switch' && current.name && target.name === current.name && target.matched.length > 1
        && !NOT_FOUND_AND_NO_POWER.some(route => route.name === target.name)
        && !Object.keys(target.params).length && !target.matched.at(-1)?.redirect) {
        await replaceApplicationPage(target);
        return;
    }
    await router.replace('/application-context');
}

let installedMenu = '';

export function clearApplicationMenu(): void {
    installedMenu = '';
    for (const route of dynamicRoutes) if (route.name && router.hasRoute(route.name)) router.removeRoute(route.name);
    dynamicRoutes[0].children = [];
    for (const route of NOT_FOUND_AND_NO_POWER) if (!router.hasRoute(route.name)) router.addRoute(route);
}

/** 单独更新匹配器，允许路由守卫在提交目标导航之前核对最新菜单。 */
export async function installApplicationMenu(routes: Awaited<ReturnType<typeof getBackEndControlRoutes>>, onlyIfChanged = false) {
    const signature = JSON.stringify(routes);
    if (onlyIfChanged && signature === installedMenu) return false;
    installedMenu = signature;
    dynamicRoutes[0].children = [...backEndComponent(routes), applicationContextRoute];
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
    // 获取路由菜单数据
    const res = await getBackEndControlRoutes();
    await installApplicationMenu(res);
}

/**
 * 设置路由到 pinia routesList 中（已处理成多级嵌套路由）及缓存多级嵌套数组处理后的一维数组
 * @description 用于左侧菜单、横向菜单的显示
 * @description 用于 tagsView、菜单搜索中：未过滤隐藏的(isHide)
 */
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
 * @description 替换 dynamicRoutes（/@/router/route）第一个顶级 children 的路由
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
 * @description 此处循环为 dynamicRoutes（/@/router/route）第一个顶级 children 的路由一维数组，非多级嵌套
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
 * @description 路径：/src/views/system/menu/component/addMenu.vue
 */
export async function setBackEndControlRefreshRoutes() {
    await getBackEndControlRoutes();
}

/**
 * 后端路由 component 转换
 * @param routes 后端返回的路由表数组
 * @returns 返回处理成函数后的 component
 */
export function backEndComponent(routes: any) {
    if (!routes) return;
    return routes.map((item: any) => {
        if (item.component) item.component = dynamicImport(dynamicViewsModules, item.component as string);
        item.children && backEndComponent(item.children);
        return item;
    });
}

/**
 * 后端路由 component 转换函数
 * @param dynamicViewsModules 获取目录下的 .vue、.tsx 全部文件
 * @param component 当前要处理项 component
 * @returns 返回处理成函数后的 component
 */
export function dynamicImport(dynamicViewsModules: Record<string, Function>, component: string) {
    const keys = Object.keys(dynamicViewsModules);

    const matchKeys = keys.filter((key) => {
        const k = key.replace(/..\/views|../, '');
        return k.startsWith(`${component}`) || k.startsWith(`/${component}`);
    });
    if (matchKeys?.length === 1) {
        const matchKey = matchKeys[0];
        return dynamicViewsModules[matchKey];
    }
    if (matchKeys?.length > 1) {
        return false;
    }
}
