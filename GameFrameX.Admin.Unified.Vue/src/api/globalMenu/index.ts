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
  AddMenuRequest,
  DeleteMenuRequest,
  GlobalMenuAddPostData,
  GlobalMenuDeletePostData,
  GlobalMenuEndpointPermissionMapGetData,
  GlobalMenuListGetData,
  GlobalMenuLoginMenuTreeGetData,
  GlobalMenuOwnButtonPermListGetData,
  GlobalMenuOwnMenuIdListGetData,
  GlobalMenuUpdatePostData,
  MenuTypeEnum,
  UpdateMenuRequest,
} from "./types";
import {
  RoleUsageEnum,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GlobalMenu<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GlobalMenu
   * @name GlobalMenuAddPost
   * @summary 增加菜单
   * @request POST:/api/GlobalMenu/Add
   */
  globalMenuAddPost = (data: AddMenuRequest, params: RequestParams = {}) =>
    this.http.request<GlobalMenuAddPostData, any>({
      path: `/api/GlobalMenu/Add`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalMenu
   * @name GlobalMenuDeletePost
   * @summary 删除菜单
   * @request POST:/api/GlobalMenu/Delete
   */
  globalMenuDeletePost = (
    data: DeleteMenuRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalMenuDeletePostData, any>({
      path: `/api/GlobalMenu/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalMenu
   * @name GlobalMenuEndpointPermissionMapGet
   * @summary 获取端点权限目录：(HttpMethod, RoutePath) → GameFrameX.Core.Authorization.EndpointPermissionEntry。 由 `ApiEndpointCatalogSync` 启动时构建并预热；此处请求期按需返回缓存，缓存缺失则即时重建。
   * @request GET:/api/GlobalMenu/EndpointPermissionMap
   */
  globalMenuEndpointPermissionMapGet = (params: RequestParams = {}) =>
    this.http.request<GlobalMenuEndpointPermissionMapGetData, any>({
      path: `/api/GlobalMenu/EndpointPermissionMap`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalMenu
   * @name GlobalMenuListGet
   * @summary 获取菜单列表
   * @request GET:/api/GlobalMenu/List
   */
  globalMenuListGet = (
    query?: {
      /** 标题 */
      title?: string;
      /** 菜单类型（1目录 2菜单 3按钮） */
      type?: MenuTypeEnum;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalMenuListGetData, any>({
      path: `/api/GlobalMenu/List`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalMenu
   * @name GlobalMenuLoginMenuTreeGet
   * @summary 获取登录菜单树；角色编辑器可请求指定用途下本人已持有的动作。
   * @request GET:/api/GlobalMenu/LoginMenuTree
   */
  globalMenuLoginMenuTreeGet = (
    query?: {
      /** 角色用途；省略时只返回导航，不返回按钮。 */
      roleUsage?: RoleUsageEnum;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalMenuLoginMenuTreeGetData, any>({
      path: `/api/GlobalMenu/LoginMenuTree`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags GlobalMenu
   * @name GlobalMenuOwnButtonPermListGet
   * @summary 获取当前应用与平台的实时按钮集合，不跨应用复用账号缓存。
   * @request GET:/api/GlobalMenu/OwnButtonPermList
   */
  globalMenuOwnButtonPermListGet = (params: RequestParams = {}) =>
    this.http.request<GlobalMenuOwnButtonPermListGetData, any>({
      path: `/api/GlobalMenu/OwnButtonPermList`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags GlobalMenu
   * @name GlobalMenuOwnMenuIdListGet
   * @summary 获取本人当前应用及平台的实时合法菜单Id集合；成员撤权在下一次请求生效。
   * @request GET:/api/GlobalMenu/OwnMenuIdList
   */
  globalMenuOwnMenuIdListGet = (params: RequestParams = {}) =>
    this.http.request<GlobalMenuOwnMenuIdListGetData, any>({
      path: `/api/GlobalMenu/OwnMenuIdList`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags GlobalMenu
   * @name GlobalMenuUpdatePost
   * @summary 更新菜单
   * @request POST:/api/GlobalMenu/Update
   */
  globalMenuUpdatePost = (
    data: UpdateMenuRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalMenuUpdatePostData, any>({
      path: `/api/GlobalMenu/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
}

export const globalMenuAddPost = (...args: Parameters<InstanceType<typeof GlobalMenu>['globalMenuAddPost']>) => getAPI(GlobalMenu).globalMenuAddPost(...args);
export const globalMenuDeletePost = (...args: Parameters<InstanceType<typeof GlobalMenu>['globalMenuDeletePost']>) => getAPI(GlobalMenu).globalMenuDeletePost(...args);
export const globalMenuEndpointPermissionMapGet = (...args: Parameters<InstanceType<typeof GlobalMenu>['globalMenuEndpointPermissionMapGet']>) => getAPI(GlobalMenu).globalMenuEndpointPermissionMapGet(...args);
export const globalMenuListGet = (...args: Parameters<InstanceType<typeof GlobalMenu>['globalMenuListGet']>) => getAPI(GlobalMenu).globalMenuListGet(...args);
export const globalMenuLoginMenuTreeGet = (...args: Parameters<InstanceType<typeof GlobalMenu>['globalMenuLoginMenuTreeGet']>) => getAPI(GlobalMenu).globalMenuLoginMenuTreeGet(...args);
export const globalMenuOwnButtonPermListGet = (...args: Parameters<InstanceType<typeof GlobalMenu>['globalMenuOwnButtonPermListGet']>) => getAPI(GlobalMenu).globalMenuOwnButtonPermListGet(...args);
export const globalMenuOwnMenuIdListGet = (...args: Parameters<InstanceType<typeof GlobalMenu>['globalMenuOwnMenuIdListGet']>) => getAPI(GlobalMenu).globalMenuOwnMenuIdListGet(...args);
export const globalMenuUpdatePost = (...args: Parameters<InstanceType<typeof GlobalMenu>['globalMenuUpdatePost']>) => getAPI(GlobalMenu).globalMenuUpdatePost(...args);
