import axios, { AxiosHeaders, type AxiosResponse, type InternalAxiosRequestConfig } from 'axios';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ignoreObsoleteApplicationRead, applyApplicationRequestContext, installApplicationResponseGuard, onApplicationAccessDenied, setApplicationRequestContext } from './applicationContext';

const baseURL = 'http://127.0.0.1:29992';

beforeEach(() => {
    setApplicationRequestContext('101');
    onApplicationAccessDenied(vi.fn());
});

describe('application request isolation', () => {
    it('scopes business reads and the explicit self permission projection, leaving platform and self actions independent', () => {
        for (const path of ['/api/gameArea/page', '/api/gameOrder/export', '/api/logOperation/page', '/api/globalMenu/loginMenuTree', '/api/systemAuth/userInfo']) {
            const config = applyApplicationRequestContext({ url: path, baseURL, headers: new AxiosHeaders() } as InternalAxiosRequestConfig);
            expect(config.headers.get('X-Application-Id'), path).toBe('101');
        }
        for (const path of ['/api/application/myList', '/api/applicationMember/grant', '/api/user/baseInfo', '/api/systemAuth/logout', '/api/file/uploadAvatar', '/api/file/uploadSignature', '/api/file/selfSignature', '/api/globalLogOperation/page', '/api/file/platformDownload', '/api/globalCache/keyList', '/api/systemJob/jobClusterList', 'https://storage.example/api/file/download']) {
            const config = applyApplicationRequestContext({ url: path, baseURL, headers: new AxiosHeaders({ 'X-Application-Id': 'forged' }) } as InternalAxiosRequestConfig);
            expect(config.headers.has('X-Application-Id'), path).toBe(false);
        }
    });

    it('cancels an old download even when its adapter resolves after a switch, without notifying a false revocation', async () => {
        let finish!: (response: AxiosResponse) => void;
        let sent!: InternalAxiosRequestConfig;
        const denied = vi.fn();
        onApplicationAccessDenied(denied);
        const client = axios.create({ baseURL, adapter: config => {
            sent = config;
            return new Promise(resolve => { finish = resolve; });
        } });
        client.interceptors.request.use(applyApplicationRequestContext);
        installApplicationResponseGuard(client);
        const response = client.post('/api/gameOrder/export');
        const assertion = expect(response).rejects.toMatchObject({ code: 'ERR_CANCELED' });
        await vi.waitFor(() => expect(finish).toBeTypeOf('function'));
        setApplicationRequestContext('202');
        finish({ data: new Blob(['private A']), status: 200, statusText: 'OK', headers: {}, config: sent, code: 0, message: '' });
        await assertion;
        await expect(response.catch(ignoreObsoleteApplicationRead)).resolves.toBeUndefined();
        expect(denied).not.toHaveBeenCalled();
        const next = applyApplicationRequestContext({ url: '/api/gameOrder/page', baseURL, headers: new AxiosHeaders() } as InternalAxiosRequestConfig);
        expect(next.headers.get('X-Application-Id')).toBe('202');
    });

    it('propagates ordinary failures and cancellations from the active application', async () => {
        for (const error of [new Error('Application context changed'), new axios.CanceledError('cancelled')]) {
            await expect(Promise.reject(error).catch(ignoreObsoleteApplicationRead)).rejects.toBe(error);
        }
    });

    it('revalidates an existing session when a scoped request is refused, without treating a platform refusal as app revocation', async () => {
        const denied = vi.fn();
        onApplicationAccessDenied(denied);
        const client = axios.create({ baseURL, adapter: async config => ({ data: { code: 20100004 }, status: 200, statusText: 'OK', headers: {}, config, code: 0, message: '' }) });
        client.interceptors.request.use(applyApplicationRequestContext);
        installApplicationResponseGuard(client);
        await client.post('/api/globalLogOperation/page');
        expect(denied).not.toHaveBeenCalled();
        await client.post('/api/gameOrder/page');
        expect(denied).toHaveBeenCalledTimes(1);
    });
});
