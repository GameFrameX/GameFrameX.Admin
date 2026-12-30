import { CanceledError, type AxiosError, type AxiosResponse, type InternalAxiosRequestConfig } from 'axios';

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
    config.headers.delete('X-Application-Id');
    if (config.applicationHeader !== 'required' && config.applicationHeader !== 'optional') return config;

    const admin = new URL(window.__env__.VITE_API_URL || window.location.origin, window.location.origin);
    const base = new URL(config.baseURL || admin.href, window.location.origin);
    const url = new URL(config.url ?? '', base);
    if (url.origin !== admin.origin || base.origin !== admin.origin) return config;
    if (!applicationId && config.applicationHeader === 'required') {
        throw new CanceledError('Application context required');
    }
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

export function guardApplicationResponse(response: AxiosResponse): void {
    if (isObsolete(response.config)) throw new ObsoleteApplicationRead();
    const version = response.headers?.['x-authorization-version'];
    if (requests.has(response.config) && typeof version === 'string') {
        const changed = !!authorizationVersion && authorizationVersion !== version;
        authorizationVersion = version;
        if (changed) authorizationChanged?.();
    }
    const code = response.data?.code ?? response.data?.Code;
    if (requests.has(response.config) && (code === 20000001 || code === 20100004)) denied?.();
}

export function guardApplicationError(error: AxiosError): void {
    if (isObsolete(error.config)) throw new ObsoleteApplicationRead();
    const status = error.response?.status;
    if (error.config && requests.has(error.config) && (status === 403 || status === 404)) denied?.();
}
