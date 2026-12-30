import {axiosInstance} from '../../../../utils/request';
import {isAxiosError} from 'axios';

/** 只向固定的本人端点发送认证请求；存量签名字段或外部 URL 不能决定请求目的地。 */
export async function loadSelfSignature(): Promise<string> {
  try {
    const response = await axiosInstance.get<Blob>('/api/file/selfSignature', {responseType: 'blob', timeout: 50_000});
    return URL.createObjectURL(response.data);
  } catch (error) {
    // 已删除或归属失效的旧签名视为无图；认证、存储与网络错误仍由请求层报告。
    if (isAxiosError(error) && error.response?.status === 404) return '';
    throw error;
  }
}
