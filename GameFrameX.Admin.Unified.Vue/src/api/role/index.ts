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
  AddRoleRequest,
  DeleteRoleRequest,
  PageRoleRequest,
  RoleAddPostData,
  RoleDeletePostData,
  RoleGrantMenuPostData,
  RoleListGetData,
  RoleMenuRequest,
  RoleOwnMenuListGetData,
  RolePagePostData,
  RoleRequest,
  RoleSetStatusPostData,
  RoleUpdatePostData,
  UpdateRoleRequest,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class Role<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags role
   * @name RoleAddPost
   * @summary 增加角色。平台角色只能绑定全局动作，应用角色模板只能绑定应用动作；菜单集合与用途冲突时整批拒绝，不写入角色。 应用管理员标识只对应用角色模板有意义，平台角色携带该标识时直接拒绝，不做静默丢弃。
   * @request POST:/api/role/add
   */
  roleAddPost = (data: AddRoleRequest, params: RequestParams = {}) =>
    this.http.request<RoleAddPostData, any>({
      path: `/api/role/add`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags role
   * @name RoleDeletePost
   * @summary 删除角色。应用角色模板已被任何应用成员持有时拒绝删除，不留失效的成员关系； 内置应用管理员模板是创建应用的前提，同样禁止删除。平台角色沿用级联清理账号绑定。
   * @request POST:/api/role/delete
   */
  roleDeletePost = (data: DeleteRoleRequest, params: RequestParams = {}) =>
    this.http.request<RoleDeletePostData, any>({
      path: `/api/role/delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags role
   * @name RoleGrantMenuPost
   * @summary 授权角色菜单。先校验角色用途与全部传入菜单的动作类别，平台角色混入应用动作或应用角色模板混入平台动作时整批原子拒绝。
   * @request POST:/api/role/grantMenu
   */
  roleGrantMenuPost = (data: RoleMenuRequest, params: RequestParams = {}) =>
    this.http.request<RoleGrantMenuPostData, any>({
      path: `/api/role/grantMenu`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags role
   * @name RoleListGet
   * @summary 获取角色列表
   * @request GET:/api/role/list
   */
  roleListGet = (params: RequestParams = {}) =>
    this.http.request<RoleListGetData, any>({
      path: `/api/role/list`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags role
   * @name RoleOwnMenuListGet
   * @summary 根据角色Id获取菜单Id集合。只返回该角色自身定义的菜单，不返回也不推断任何账号在应用内的成员关系。
   * @request GET:/api/role/ownMenuList
   */
  roleOwnMenuListGet = (
    query: {
      /** 是否启用 */
      isEnabled?: boolean;
      /**
       * @format int64
       * @min 1
       * @max 9223372036854776000
       */
      id: number;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<RoleOwnMenuListGetData, any>({
      path: `/api/role/ownMenuList`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags role
   * @name RolePagePost
   * @summary 获取角色分页列表。回显角色用途与应用管理员标识，供管理端区分平台角色与只读的应用角色模板。
   * @request POST:/api/role/page
   */
  rolePagePost = (data: PageRoleRequest, params: RequestParams = {}) =>
    this.http.request<RolePagePostData, any>({
      path: `/api/role/page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags role
   * @name RoleSetStatusPost
   * @summary 设置角色状态。在模板行版本条件确认的保护下复查成员，仍承载成员的管理员模板不得停用；先替换管理员并撤销旧模板成员后再操作。
   * @request POST:/api/role/setStatus
   */
  roleSetStatusPost = (data: RoleRequest, params: RequestParams = {}) =>
    this.http.request<RoleSetStatusPostData, any>({
      path: `/api/role/setStatus`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags role
   * @name RoleUpdatePost
   * @summary 更新角色。用途与管理员标识未传时保持原值；携带时按目标用途校验菜单集合，冲突则整批拒绝且不改动角色。 用途只在角色尚未绑定账号或应用成员时允许变更，已绑定的角色变更会被明确拒绝，不会把平台角色悄悄转成应用角色或反向转换。 管理员模板仍被任一应用成员持有时，不允许取消管理员标识或停用；须先在每个应用授予替代管理员并撤销旧模板成员，再维护模板。
   * @request POST:/api/role/update
   */
  roleUpdatePost = (data: UpdateRoleRequest, params: RequestParams = {}) =>
    this.http.request<RoleUpdatePostData, any>({
      path: `/api/role/update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
}

export const roleAddPost = (...args: Parameters<InstanceType<typeof Role>['roleAddPost']>) => getAPI(Role).roleAddPost(...args);
export const roleDeletePost = (...args: Parameters<InstanceType<typeof Role>['roleDeletePost']>) => getAPI(Role).roleDeletePost(...args);
export const roleGrantMenuPost = (...args: Parameters<InstanceType<typeof Role>['roleGrantMenuPost']>) => getAPI(Role).roleGrantMenuPost(...args);
export const roleListGet = (...args: Parameters<InstanceType<typeof Role>['roleListGet']>) => getAPI(Role).roleListGet(...args);
export const roleOwnMenuListGet = (...args: Parameters<InstanceType<typeof Role>['roleOwnMenuListGet']>) => getAPI(Role).roleOwnMenuListGet(...args);
export const rolePagePost = (...args: Parameters<InstanceType<typeof Role>['rolePagePost']>) => getAPI(Role).rolePagePost(...args);
export const roleSetStatusPost = (...args: Parameters<InstanceType<typeof Role>['roleSetStatusPost']>) => getAPI(Role).roleSetStatusPost(...args);
export const roleUpdatePost = (...args: Parameters<InstanceType<typeof Role>['roleUpdatePost']>) => getAPI(Role).roleUpdatePost(...args);
