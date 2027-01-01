import {afterEach, describe, expect, it, vi} from 'vitest';
import {AxiosError} from 'axios';
import {fileSelfSignatureGet} from '../../../../../api/file';
import {loadSelfSignature} from './selfSignature';

vi.mock('../../../../../api/file', () => ({fileSelfSignatureGet: vi.fn()}));

afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); });

describe('本人签名内容加载', () => {
  it('将返回的内容流作为 Blob 展示，旧字段不参与外部地址请求', async () => {
    const blob = new Blob(['signature'], {type: 'image/png'});
    vi.mocked(fileSelfSignatureGet).mockResolvedValue({data: blob} as Awaited<ReturnType<typeof fileSelfSignatureGet>>);
    const create = vi.fn(() => 'blob:private-signature');
    vi.stubGlobal('URL', {createObjectURL: create});
    expect(await loadSelfSignature()).toBe('blob:private-signature');
    expect(fileSelfSignatureGet).toHaveBeenCalledWith({format: 'blob', timeout: 50_000});
    expect(create).toHaveBeenCalledWith(blob);
  });

  it('失效或已删签名不显示图片，认证失败仍然拒绝', async () => {
    const missing = new AxiosError('missing', 'ERR_BAD_REQUEST', undefined, undefined, {status: 404} as never);
    vi.mocked(fileSelfSignatureGet).mockRejectedValueOnce(missing);
    expect(await loadSelfSignature()).toBe('');
    const unauthorized = new AxiosError('unauthorized', 'ERR_BAD_REQUEST', undefined, undefined, {status: 401} as never);
    vi.mocked(fileSelfSignatureGet).mockRejectedValueOnce(unauthorized);
    await expect(loadSelfSignature()).rejects.toBe(unauthorized);
  });
});
