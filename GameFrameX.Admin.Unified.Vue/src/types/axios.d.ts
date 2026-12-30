/* eslint-disable */
import * as axios from 'axios';

// 扩展 axios 数据返回类型，可自行扩展
declare module 'axios' {
    interface AxiosRequestConfig {
        /** 生成器从 OpenAPI 请求头参数提取，业务调用不传应用 ID。 */
        applicationHeader?: 'none' | 'optional' | 'required';
    }

    export interface AxiosResponse<T = any> {
        code: number;
        data: T;
        message: string;
        type?: string;

        [key: string]: T;
    }
}
