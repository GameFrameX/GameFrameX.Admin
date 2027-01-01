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
  GameLoginConfigurationAddPostData,
  GameLoginConfigurationDeletePostData,
  GameLoginConfigurationDeleteRequest,
  GameLoginConfigurationListPostData,
  GameLoginConfigurationPolicyUpdateRequest,
  GameLoginConfigurationSaveRequest,
  GameLoginConfigurationUpdatePolicyPostData,
  GameLoginConfigurationUpdatePostData,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameLoginConfiguration<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameLoginConfiguration
   * @name GameLoginConfigurationAddPost
   * @summary 新增登录配置。
   * @request POST:/api/GameLoginConfiguration/Add
   */
  gameLoginConfigurationAddPost = (
    data: GameLoginConfigurationSaveRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameLoginConfigurationAddPostData, any>({
      path: `/api/GameLoginConfiguration/Add`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameLoginConfiguration
   * @name GameLoginConfigurationDeletePost
   * @summary 删除登录配置。
   * @request POST:/api/GameLoginConfiguration/Delete
   */
  gameLoginConfigurationDeletePost = (
    data: GameLoginConfigurationDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameLoginConfigurationDeletePostData, any>({
      path: `/api/GameLoginConfiguration/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameLoginConfiguration
   * @name GameLoginConfigurationListPost
   * @summary 查询登录配置。
   * @request POST:/api/GameLoginConfiguration/List
   */
  gameLoginConfigurationListPost = (params: RequestParams = {}) =>
    this.http.request<GameLoginConfigurationListPostData, any>({
      path: `/api/GameLoginConfiguration/List`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameLoginConfiguration
   * @name GameLoginConfigurationUpdatePost
   * @summary 编辑登录配置。
   * @request POST:/api/GameLoginConfiguration/Update
   */
  gameLoginConfigurationUpdatePost = (
    data: GameLoginConfigurationSaveRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameLoginConfigurationUpdatePostData, any>({
      path: `/api/GameLoginConfiguration/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameLoginConfiguration
   * @name GameLoginConfigurationUpdatePolicyPost
   * @summary 设置应用登录方式。
   * @request POST:/api/GameLoginConfiguration/UpdatePolicy
   */
  gameLoginConfigurationUpdatePolicyPost = (
    data: GameLoginConfigurationPolicyUpdateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameLoginConfigurationUpdatePolicyPostData, any>({
      path: `/api/GameLoginConfiguration/UpdatePolicy`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameLoginConfigurationAddPost = (...args: Parameters<InstanceType<typeof GameLoginConfiguration>['gameLoginConfigurationAddPost']>) => getAPI(GameLoginConfiguration).gameLoginConfigurationAddPost(...args);
export const gameLoginConfigurationDeletePost = (...args: Parameters<InstanceType<typeof GameLoginConfiguration>['gameLoginConfigurationDeletePost']>) => getAPI(GameLoginConfiguration).gameLoginConfigurationDeletePost(...args);
export const gameLoginConfigurationListPost = (...args: Parameters<InstanceType<typeof GameLoginConfiguration>['gameLoginConfigurationListPost']>) => getAPI(GameLoginConfiguration).gameLoginConfigurationListPost(...args);
export const gameLoginConfigurationUpdatePost = (...args: Parameters<InstanceType<typeof GameLoginConfiguration>['gameLoginConfigurationUpdatePost']>) => getAPI(GameLoginConfiguration).gameLoginConfigurationUpdatePost(...args);
export const gameLoginConfigurationUpdatePolicyPost = (...args: Parameters<InstanceType<typeof GameLoginConfiguration>['gameLoginConfigurationUpdatePolicyPost']>) => getAPI(GameLoginConfiguration).gameLoginConfigurationUpdatePolicyPost(...args);
