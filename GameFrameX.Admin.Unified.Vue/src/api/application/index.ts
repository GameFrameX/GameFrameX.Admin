/* eslint-disable */
/* tslint:disable */
/*
 * ---------------------------------------------------------------
 * ## THIS FILE WAS GENERATED VIA SWAGGER-TYPESCRIPT-API        ##
 * ##                                                           ##
 * ## AUTHOR: acacode                                           ##
 * ## SOURCE: https://github.com/acacode/swagger-typescript-api ##
 * ---------------------------------------------------------------
 */

import {
  AddApplicationRequest,
  ApplicationAddPostData,
  ApplicationLoginSettingsUpdateRequest,
  ApplicationMyListPostData,
  ApplicationUpdateLoginSettingsPostData,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class Application<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * @description Creates an application. Creating is a platform-level permission and the operator is taken from the login state only; the application and the creator's administrator membership are written in one transaction.
   *
   * @tags Application
   * @name ApplicationAddPost
   * @summary 创建事务先按登录身份锁定并复核创建者账号，再锁定并复核内置管理员模板。创建者是后台级权限，当前操作者只取登录态；创建应用与授予创建者应用管理员角色在同一事务内完成。
   * @request POST:/api/Application/Add
   */
  applicationAddPost = (
    data: AddApplicationRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<ApplicationAddPostData, any>({
      path: `/api/Application/Add`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * @description Lists the applications the current account is authorized for. An account without any grant gets an empty list and a zero total; no fallback application is provided.
   *
   * @tags Application
   * @name ApplicationMyListPost
   * @summary 查询本人已授权的应用列表。零授权返回空集合与总数零，不提供默认兜底应用。
   * @request POST:/api/Application/MyList
   */
  applicationMyListPost = (params: RequestParams = {}) =>
    this.http.request<ApplicationMyListPostData, any>({
      path: `/api/Application/MyList`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags Application
   * @name ApplicationUpdateLoginSettingsPost
   * @summary 设置当前应用内所有分包共享的登录方式与微信凭据来源。
   * @request POST:/api/Application/UpdateLoginSettings
   */
  applicationUpdateLoginSettingsPost = (
    data: ApplicationLoginSettingsUpdateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<ApplicationUpdateLoginSettingsPostData, any>({
      path: `/api/Application/UpdateLoginSettings`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const applicationAddPost = (...args: Parameters<InstanceType<typeof Application>['applicationAddPost']>) => getAPI(Application).applicationAddPost(...args);
export const applicationMyListPost = (...args: Parameters<InstanceType<typeof Application>['applicationMyListPost']>) => getAPI(Application).applicationMyListPost(...args);
export const applicationUpdateLoginSettingsPost = (...args: Parameters<InstanceType<typeof Application>['applicationUpdateLoginSettingsPost']>) => getAPI(Application).applicationUpdateLoginSettingsPost(...args);
