import {nextTick, ref} from 'vue';
import {createRouter, createWebHashHistory, type RouteLocationNormalized} from 'vue-router';
import NProgress from 'nprogress';
import 'nprogress/nprogress.css';
import pinia from '../stores/index';
import {storeToRefs} from 'pinia';
import {useKeepAliveNamesStore} from '../stores/keepAliveNames';
import {useRoutesListStore} from '../stores/routesList';
import {useThemeConfigStore} from '../stores/themeConfig';
import {session} from '../utils/storage';
import {staticRoutes, NOT_FOUND_AND_NO_POWER} from './route';
import {initFrontEndControlRoutes} from './frontEnd';
import {initBackEndControlRoutes} from './backEnd';
import {clearTokens} from '../utils/http/shared';
import {showWarning} from '../utils/message';
import {t} from '../i18n/index';
import {useApplicationStore} from '../stores/application';

/**
 * 1、前端控制路由时：isRequestRoutes 为 false，需要写 roles，需要走 setFilterRoute 方法。
 * 2、后端控制路由时：isRequestRoutes 为 true，不需要写 roles，不需要走 setFilterRoute 方法），
 * 相关方法已拆解到对应的 `backEnd.ts` 与 `frontEnd.ts`（他们互不影响，不需要同时改 2 个文件）。
 * 特别说明：
 * 1、前端控制：路由菜单由前端去写（无菜单管理界面，有角色管理界面），角色管理中有 roles 属性，需返回到 userInfo 中。
 * 2、后端控制：路由菜单由后端返回（有菜单管理界面、有角色管理界面）
 */

// 注意：不能在此处（模块初始化期）useThemeConfigStore——当前模块参与了一条 store 循环依赖，
// 此时 persistedstate 插件尚未注册（实测 _p=0），顶层创建 store 会使其持久化静默失效。
// isRequestRoutes 仅路由守卫（运行期）使用，改为守卫内惰性读取。

/**
 * 创建一个可以被 Vue 应用程序使用的路由实例
 * @method createRouter(options: RouterOptions): Router
 * @link 参考：https://next.router.vuejs.org/zh/api/#createrouter
 */
export const router = createRouter({
    history: createWebHashHistory(),
    /**
     * 说明：
     * 1、NOT_FOUND_AND_NO_POWER 默认添加 404、401 界面，防止一直提示 No match found for location with path 'xxx'
     * 2、backEnd.ts(后端控制路由)、frontEnd.ts(前端控制路由) 中也需要加 NOT_FOUND_AND_NO_POWER 404、401 界面。
     *    防止 404、401 不在 layout 布局中，不设置的话，404、401 界面将全屏显示
     */
    routes: [...NOT_FOUND_AND_NO_POWER, ...staticRoutes],
});

/**
 * 路由多级嵌套数组处理成一维数组
 * @param arr 传入路由菜单数据数组
 * @returns 返回处理后的一维路由菜单数组
 */
export function formatFlatteningRoutes(arr: any) {
    if (arr.length <= 0) return false;
    for (let i = 0; i < arr.length; i++) {
        if (arr[i].children) {
            arr = arr.slice(0, i + 1).concat(arr[i].children, arr.slice(i + 1));
        }
    }
    return arr;
}

/**
 * 一维数组处理成多级嵌套数组（只保留二级：也就是二级以上全部处理成只有二级，keep-alive 支持二级缓存）
 * @description isKeepAlive 处理 `name` 值，进行缓存。顶级关闭，全部不缓存
 * @link 参考：https://v3.cn.vuejs.org/api/built-in-components.html#keep-alive
 * @param arr 处理后的一维路由菜单数组
 * @returns 返回将一维数组重新处理成 `定义动态路由（dynamicRoutes）` 的格式
 */
export function formatTwoStageRoutes(arr: any) {
    if (arr.length <= 0) return false;
    const newArr: any = [];
    const cacheList: Array<string> = [];
    arr.forEach((v: any) => {
        if (v.path == null || v.path == undefined) return;

        if (v.path === '/') {
            newArr.push({
                component: v.component,
                name: v.name,
                path: v.path,
                redirect: v.redirect,
                meta: v.meta,
                children: []
            });
        } else {
            // 判断是否是动态路由（xx/:id/:name），用于 tagsView 等中使用
            // 修复：https://gitee.com/lyt-top/vue-next-admin/issues/I3YX6G
            if (v.meta && v.path.indexOf('/:') > -1) {
                v.meta['isDynamic'] = true;
                v.meta['isDynamicPath'] = v.path;
            }
            newArr[0].children.push({...v});
            // 存 name 值，keep-alive 中 include 使用，实现路由的缓存
            // 路径：/@/layout/routerView/parent.vue
            if (newArr[0].meta?.isKeepAlive && v.meta?.isKeepAlive) {
                cacheList.push(v.name);
                const stores = useKeepAliveNamesStore(pinia);
                stores.setCacheKeepAlive(cacheList);
            }
        }
    });
    return newArr;
}

// 普通导航仅卸载旧内容，首次加载和历史跳转隐藏整个布局。仅最新的已提交导航可以恢复它。
export const navigationAccess = ref<'checking' | 'navigating' | 'failed' | 'ready'>('ready');
let pendingRoute: RouteLocationNormalized | undefined;
let retryPath = '';
// 更新动态匹配器后 Vue Router 会重新进入守卫。只交接本次重定向的已核验记录。
let verifiedRematch: {
    origin: RouteLocationNormalized | NonNullable<RouteLocationNormalized['redirectedFrom']>;
    path: string;
    record: RouteLocationNormalized['matched'][number] | undefined;
    revision: number;
} | undefined;

// 只放行本轮新菜单匹配的页面。强制重新匹配，同时由 afterEach 更新当前历史项的应用归属。
let applicationReplacement: { path: string; record: RouteLocationNormalized['matched'][number]; revision: number } | undefined;

export async function replaceApplicationPage(target: ReturnType<typeof router.resolve>) {
    const replacement = {path: target.fullPath, record: target.matched.at(-1)!, revision: useApplicationStore(pinia).revision};
    applicationReplacement = replacement;
    try {
        const failure = await router.replace({path: target.path, force: true});
        if (failure) throw failure;
    } finally {
        if (applicationReplacement === replacement) applicationReplacement = undefined;
    }
}

export function retryNavigation() {
    const {path, query, hash} = router.resolve(retryPath || router.currentRoute.value.fullPath);
    return router.replace({path, query, hash, force: true});
}

// 浏览器整页往返缓存可绕过 SPA 守卫。冻结前卸载，恢复时重新走正常路由。
window.addEventListener('pagehide', event => {
    if (event.persisted && session.get('token')) navigationAccess.value = 'checking';
});
window.addEventListener('pageshow', event => {
    if (event.persisted && session.get('token')) void retryNavigation();
});

// 路由加载前
router.beforeEach(async (to, from) => {
    NProgress.configure({showSpinner: false});
    if (to.meta.title) NProgress.start();
    const rematch = verifiedRematch;
    verifiedRematch = undefined;
    pendingRoute = to;
    const token = session.get('token');
    if (!token) useApplicationStore(pinia).reset();
    if (to.path === '/login' && !token) {
        NProgress.done();
        return true;
    }
    if (!token) {
        session.clear();
        NProgress.done();
        return `/login?redirect=${to.path}&params=${JSON.stringify(to.query ? to.query : to.params)}`;
    }
    if (to.path === '/login') {
        NProgress.done();
        return '/application-context';
    }
    const application = useApplicationStore(pinia);
    const storesRoutesList = useRoutesListStore(pinia);
    const {routesList} = storeToRefs(storesRoutesList);
    const requestRoutes = useThemeConfigStore(pinia).themeConfig.isRequestRoutes;
    if (applicationReplacement && application.loading && application.selectedApplicationId
        && applicationReplacement.revision === application.revision && applicationReplacement.path === to.fullPath
        && applicationReplacement.record === to.matched.at(-1)) {
        applicationReplacement = undefined;
        return true;
    }
    // 切换期间阻止其它业务导航。
    if (application.loading && navigationAccess.value === 'ready' && to.path !== '/application-context') return false;
    const alreadyVerified = rematch && to.redirectedFrom === rematch.origin && to.fullPath === rematch.path
        && to.matched.at(-1) === rematch.record && application.revision === rematch.revision && application.ready && !application.loading;
    const bootstrap = routesList.value.length === 0;
    const contextPage = to.path === '/application-context';
    const verifyContextPage = !!application.selectedApplicationId && !application.loading;
    if (!alreadyVerified && (bootstrap || (requestRoutes && (!contextPage || verifyContextPage)))) {
        const preserveLayout = !bootstrap && from.path !== '/login' && from.matched.length > 0
            && window.location.hash.slice(1) === from.fullPath && to.fullPath !== from.fullPath
            && (navigationAccess.value === 'ready' || navigationAccess.value === 'navigating');
        navigationAccess.value = preserveLayout ? 'navigating' : 'checking';
        retryPath = to.fullPath;
        await nextTick();
        if (pendingRoute !== to) return false;
        // push 的目标尚未写入浏览器历史；pop/reload 的目标已是当前历史项。
        const previousId = application.selectedApplicationId;
        const entry = window.history.state;
        const entryApplication = entry?.current === to.fullPath ? entry.applicationId : undefined;
        try {
            if (bootstrap) {
                if (requestRoutes) {
                    const noPower = await initBackEndControlRoutes();
                    if (noPower) {
                        clearTokens();
                        showWarning(t('message.login.account.noPermission'));
                        return '/login';
                    }
                } else {
                    await initFrontEndControlRoutes();
                }
            } else {
                await application.verifyRoute();
            }
            if (pendingRoute !== to) return false;
            const expectedId = entryApplication || previousId;
            if (!contextPage && expectedId && expectedId !== application.selectedApplicationId) {
                return {path: '/application-context', replace: true, force: true};
            }
            const matched = router.resolve(to.fullPath);
            if (matched.name === 'notFound' && !application.selectedApplicationId) return '/application-context';
            if (to.matched.at(-1) !== matched.matched.at(-1)) {
                if (!bootstrap && matched.name === 'notFound') return '/401';
                verifiedRematch = {origin: to.redirectedFrom ?? to, path: to.fullPath, record: matched.matched.at(-1), revision: application.revision};
                return to.fullPath;
            }
        } catch {
            if (pendingRoute === to) navigationAccess.value = 'failed';
            return false;
        }
    }
    if (to.path.startsWith('/audit/log')) {
        return router.hasRoute('applicationAudit') ? '/audit/application' : '/401';
    }
    return true;
});

// 懒加载页面也可能在核权完成后加载失败，保持整壳隐藏并开放重试。
router.onError((_error, to) => {
    if (pendingRoute === to && navigationAccess.value !== 'ready') {
        retryPath = to.fullPath;
        navigationAccess.value = 'failed';
    }
    NProgress.done();
});

// 路由加载后
router.afterEach((to, _from, failure) => {
    if (!failure && pendingRoute === to) {
        navigationAccess.value = 'ready';
        retryPath = '';
        router.options.history.replace(to.fullPath, {applicationId: useApplicationStore(pinia).selectedApplicationId});
    }
    NProgress.done();
});

// 导出路由
export default router;
