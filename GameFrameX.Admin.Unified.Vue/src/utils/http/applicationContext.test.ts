import axios, { AxiosHeaders, type AxiosResponse, type InternalAxiosRequestConfig } from 'axios';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ignoreObsoleteApplicationRead, applyApplicationRequestContext, onApplicationAccessDenied, setApplicationRequestContext } from './applicationContext';

vi.mock('../../stores/server', () => ({ useServerStore: vi.fn() }));
vi.mock('../../i18n/index', () => ({ t: (key: string) => key, te: () => false }));
vi.mock('../message', () => ({ showError: vi.fn() }));

const baseURL = 'http://127.0.0.1:29992';

vi.stubGlobal('__env__', { VITE_API_URL: baseURL });
const { axiosInstance, sharedHttpClient } = await import('../request');
const { gamePlayerOrderPagePost, gamePlayerOrderExportPost } = await import('../../api/gamePlayerOrder');
const { globalLogOperationPagePost } = await import('../../api/globalLogOperation');
const { systemAuthUserInfoGet } = await import('../../api/systemAuth');
const { applicationMyListPost } = await import('../../api/application');
const { fileSelfSignatureGet, fileExportDownloadGet } = await import('../../api/file');
const { systemCacheValueGet } = await import('../../api/systemCache');

beforeEach(() => {
    setApplicationRequestContext('101');
    onApplicationAccessDenied(vi.fn());
});

describe('application request isolation', () => {
    it('shares timeout defaults across generated and handwritten requests and honors overrides', async () => {
        expect(sharedHttpClient.instance).toBe(axiosInstance);
        expect(axiosInstance.defaults.timeout).toBe(30_000);
        const adapter = async (config: InternalAxiosRequestConfig) => ({
            data: { code: 0 }, status: 200, statusText: 'OK', headers: {}, config, code: 0, message: '',
        });
        const generated = await sharedHttpClient.request({ path: '/api/gamePlayerOrder/page', method: 'POST', adapter });
        expect(generated.config.timeout).toBe(30_000);
        expect((await axiosInstance.get('/api/user/baseInfo', { adapter })).config.timeout).toBe(30_000);
        expect((await axiosInstance.get('/api/application/myList', { adapter })).config.timeout).toBe(30_000);
        expect((await axiosInstance.get('/api/application/myList', { adapter, timeout: 50_000 })).config.timeout).toBe(50_000);
    });

    it('uses generated metadata for required, optional, and independent operations', async () => {
        const adapter = vi.fn(async (config: InternalAxiosRequestConfig) => ({
            data: { code: 0 }, status: 200, statusText: 'OK', headers: {}, config, code: 0, message: '',
        }));
        const options = { adapter, headers: { 'X-Application-Id': 'forged' } };
        for (const response of [
            await gamePlayerOrderPagePost({}, options), await systemCacheValueGet('example', options),
            await systemAuthUserInfoGet(options), await fileExportDownloadGet({ id: 1 }, options),
        ]) {
            expect(response.config.headers.get('X-Application-Id')).toBe('101');
        }
        for (const response of [await applicationMyListPost(options), await fileSelfSignatureGet(options)]) {
            expect(response.config.headers.has('X-Application-Id')).toBe(false);
            expect(response.config.signal).toBeUndefined();
        }
        setApplicationRequestContext('');
        expect((await systemAuthUserInfoGet(options)).config.headers.has('X-Application-Id')).toBe(false);
        adapter.mockClear();
        await expect(gamePlayerOrderPagePost({}, options)).rejects.toMatchObject({ code: 'ERR_CANCELED' });
        expect(adapter).not.toHaveBeenCalled();
    });

    it('strips forged headers on unmarked requests and external origins', () => {
        for (const options of [{}, { url: 'https://storage.example/file', applicationHeader: 'required' },
            { baseURL: 'https://storage.example', applicationHeader: 'optional' }]) {
            const config = applyApplicationRequestContext({
                baseURL, url: '/example', ...options, headers: new AxiosHeaders({ 'X-Application-Id': 'forged' }),
            } as InternalAxiosRequestConfig);
            expect(config.headers.has('X-Application-Id')).toBe(false);
        }
    });

    it('cancels an old download even when its adapter resolves after a switch, without notifying a false revocation', async () => {
        let finish!: (response: AxiosResponse) => void;
        let sent!: InternalAxiosRequestConfig;
        const denied = vi.fn();
        onApplicationAccessDenied(denied);
        const response = gamePlayerOrderExportPost({}, { adapter: config => {
            sent = config;
            return new Promise(resolve => { finish = resolve; });
        } });
        const assertion = expect(response).rejects.toMatchObject({ code: 'ERR_CANCELED' });
        await vi.waitFor(() => expect(finish).toBeTypeOf('function'));
        setApplicationRequestContext('202');
        finish({ data: new Blob(['private A']), status: 200, statusText: 'OK', headers: {}, config: sent, code: 0, message: '' });
        await assertion;
        await expect(response.catch(ignoreObsoleteApplicationRead)).resolves.toBeUndefined();
        expect(denied).not.toHaveBeenCalled();
        const next = applyApplicationRequestContext({ applicationHeader: 'required', baseURL, headers: new AxiosHeaders() } as InternalAxiosRequestConfig);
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
        const adapter = async (config: InternalAxiosRequestConfig) => ({ data: { code: 20100004 }, status: 200, statusText: 'OK', headers: {}, config, code: 0, message: '' });
        await expect(globalLogOperationPagePost({}, { adapter })).rejects.toMatchObject({ code: 20100004 });
        expect(denied).not.toHaveBeenCalled();
        await expect(gamePlayerOrderPagePost({}, { adapter })).rejects.toMatchObject({ code: 20100004 });
        expect(denied).toHaveBeenCalledTimes(1);
    });
});
