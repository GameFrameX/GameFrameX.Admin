import { CanceledError, type AxiosInstance, type AxiosResponse, type InternalAxiosRequestConfig } from 'axios';

// 这些入口只处理平台或本人数据。混合服务按动作区分，不能按 system/file 前缀放行。
const independentServices: Record<string, true | undefined> = {
    systemauth: true, systemconst: true, user: true, role: true, globalmenu: true,
    globaldictionarydata: true, globaldictionarytype: true, globallanguage: true,
    globalplatform: true, globalchanneldefinition: true, platformcaptchaconfig: true,
    platformjwtconfig: true, platformloggingconfig: true, platformpasswordpolicyconfig: true,
    platformratelimitconfig: true, systemconfig: true, systememailprovider: true,
    systemopenaccess: true, systemdatabase: true, objectstorageconfig: true,
    systemmessage: true, application: true, applicationmember: true, globalcache: true,
    globalsystemjob: true, globallogoperation: true, globallogexception: true,
    globallogvisit: true, globallogdiff: true,
};
const contextualSelf: Record<string, true | undefined> = {
    'globalmenu/loginmenutree': true, 'globalmenu/ownbuttonpermlist': true,
    'globalmenu/ownmenuidlist': true, 'systemauth/userinfo': true,
};
const independentActions: Record<string, true | undefined> = {
    'systemjob/cancelsleep': true, 'systemjob/jobclusterlist': true, 'systemjob/persistall': true,
    'file/platformpage': true, 'file/platformdownload': true, 'file/selfdownload': true,
    'file/uploadavatar': true, 'file/uploadsignature': true, 'file/selfsignature': true,
};

const navigationReads = new Set([
    'application/mylist', 'systemauth/watermarkconfig', 'systemconst/list',
    'globaldictionarytype/alldictlist', 'gamearea/page',
]);

let applicationId = '';
let generation = 0;
let authorizationVersion = '';
let authorizationChanged: (() => void) | undefined;

export function onApplicationAuthorizationChanged(callback: () => void): void {
    authorizationChanged = callback;
}
let controller = new AbortController();
let denied: (() => void) | undefined;
let resetSession: (() => void) | undefined;
const requests = new WeakMap<InternalAxiosRequestConfig, number>();

export function setApplicationRequestContext(id: string, preserveObservedVersion = false): void {
    if (!preserveObservedVersion || applicationId !== id) authorizationVersion = '';
    controller.abort();
    controller = new AbortController();
    applicationId = id;
    generation += 1;
}

/** 登出时同步取消旧请求并清除当前账号的应用状态。 */
export function clearApplicationSession(): boolean {
    if (resetSession) {
        resetSession();
        return true;
    }
    setApplicationRequestContext('');
    return false;
}

export function onApplicationSessionCleared(callback: () => void): void {
    resetSession = callback;
}

export function onApplicationAccessDenied(callback: () => void): void {
    denied = callback;
}

export function applyApplicationRequestContext(config: InternalAxiosRequestConfig): InternalAxiosRequestConfig {
    const url = new URL(config.url ?? '', config.baseURL || window.location.origin);
    // 应用头不能被带到对象存储或其他外部地址。
    const apiOrigin = new URL(config.baseURL || window.location.origin, window.location.origin).origin;
    config.headers.delete('X-Application-Id');
    if (url.origin !== apiOrigin) return config;
    const segments = url.pathname.toLowerCase().split('/').filter(Boolean);
    const apiIndex = segments.indexOf('api');
    if (apiIndex < 0) return config;
    const service = segments[apiIndex + 1] ?? '';
    const action = `${service}/${segments[apiIndex + 2] ?? ''}`;
    // 进入路由依赖的读取须能退出等待，超时后由壳提供重试入口。
    if (!config.timeout && (contextualSelf[action] || navigationReads.has(action))) config.timeout = 15000;
    const contextual = contextualSelf[action];
    if (!contextual && (independentServices[service] || independentActions[action])) return config;
    if (applicationId) config.headers.set('X-Application-Id', applicationId);
    requests.set(config, generation);
    const signal = config.signal;
    if (!signal) config.signal = controller.signal;
    else {
        const combined = new AbortController();
        const abort = () => combined.abort();
        if (signal.aborted || controller.signal.aborted) abort();
        else {
            signal.addEventListener?.('abort', abort, { once: true });
            controller.signal.addEventListener('abort', abort, { once: true });
        }
        config.signal = combined.signal;
    }
    return config;
}

function isObsolete(config?: InternalAxiosRequestConfig): boolean {
    return !!config && requests.has(config) && requests.get(config) !== generation;
}

class ObsoleteApplicationRead extends CanceledError<unknown> {
    constructor() {
        super('Application context changed');
    }
}

/** 仅在页面读取链末端处理应用切换，保留普通取消和业务错误。 */
export function ignoreObsoleteApplicationRead(error: unknown): void {
    if (!(error instanceof ObsoleteApplicationRead)) throw error;
}

export function installApplicationResponseGuard(instance: AxiosInstance): void {
    instance.interceptors.response.use((response: AxiosResponse) => {
        if (isObsolete(response.config)) throw new ObsoleteApplicationRead();
        const version = response.headers?.['x-authorization-version'];
        if (requests.has(response.config) && typeof version === 'string') {
            const changed = !!authorizationVersion && authorizationVersion !== version;
            authorizationVersion = version;
            if (changed) authorizationChanged?.();
        }
        const code = response.data?.code ?? response.data?.Code;
        if (requests.has(response.config) && (code === 20000001 || code === 20100004)) denied?.();
        return response;
    }, (error) => {
        if (isObsolete(error.config)) return Promise.reject(new ObsoleteApplicationRead());
        if (error.config && requests.has(error.config) && [403, 404].includes(error.response?.status)) denied?.();
        return Promise.reject(error);
    });
}
