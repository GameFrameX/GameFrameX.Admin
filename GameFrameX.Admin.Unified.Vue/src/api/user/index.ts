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
  AddUserRequest,
  ChangePwdRequest,
  DeleteUserRequest,
  PageUserRequest,
  ResetPwdUserRequest,
  UpdateBaseInfoRequest,
  UpdateUserRequest,
  UserAddPostData,
  UserBaseInfoGetData,
  UserBaseInfoPostData,
  UserChangePwdPostData,
  UserDeletePostData,
  UserGrantRolePostData,
  UserOwnRoleListGetData,
  UserPagePostData,
  UserRequest,
  UserResetPwdPostData,
  UserRoleRequest,
  UserSetStatusPostData,
  UserUpdatePostData,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class User<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags User
   * @name UserAddPost
   * @summary 增加用户
   * @request POST:/api/User/Add
   */
  userAddPost = (data: AddUserRequest, params: RequestParams = {}) =>
    this.http.request<UserAddPostData, any>({
      path: `/api/User/Add`,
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
   * @tags User
   * @name UserBaseInfoGet
   * @summary 查看用户基本信息。仅作用于当前登录账号本人。
   * @request GET:/api/User/BaseInfo
   */
  userBaseInfoGet = (params: RequestParams = {}) =>
    this.http.request<UserBaseInfoGetData, any>({
      path: `/api/User/BaseInfo`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags User
   * @name UserBaseInfoPost
   * @summary 更新用户基本信息。仅允许修改当前登录账号本人的资料，目标账号、启用状态与凭证列不接受入参。
   * @request POST:/api/User/BaseInfo
   */
  userBaseInfoPost = (
    data: UpdateBaseInfoRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<UserBaseInfoPostData, any>({
      path: `/api/User/BaseInfo`,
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
   * @tags User
   * @name UserChangePwdPost
   * @summary 修改用户密码
   * @request POST:/api/User/ChangePwd
   */
  userChangePwdPost = (data: ChangePwdRequest, params: RequestParams = {}) =>
    this.http.request<UserChangePwdPostData, any>({
      path: `/api/User/ChangePwd`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * @description Deletes a back-office account. The account row, its platform roles, every active application membership of the account and the domain-separated audit trail are written in one transaction; any failure rolls everything back, so a partial revocation cannot remain. 留痕分域：全局操作日志只记一条最小删除事件（不含应用名称与成员关系）；该账号曾有授权的每个应用各记一条仅含本应用被作废角色的撤权记录。
   *
   * @tags User
   * @name UserDeletePost
   * @summary 删除后台账号。账号本体、平台角色、该账号在全部应用的有效成员授权及分域留痕在同一事务内完成，任一步失败整体回滚，不存在部分撤权。
   * @request POST:/api/User/Delete
   */
  userDeletePost = (data: DeleteUserRequest, params: RequestParams = {}) =>
    this.http.request<UserDeletePostData, any>({
      path: `/api/User/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags User
   * @name UserGrantRolePost
   * @summary 授权用户角色
   * @request POST:/api/User/GrantRole
   */
  userGrantRolePost = (data: UserRoleRequest, params: RequestParams = {}) =>
    this.http.request<UserGrantRolePostData, any>({
      path: `/api/User/GrantRole`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags User
   * @name UserOwnRoleListGet
   * @summary 获取用户拥有角色集合
   * @request GET:/api/User/OwnRoleList/{userId}
   */
  userOwnRoleListGet = (userId: number, params: RequestParams = {}) =>
    this.http.request<UserOwnRoleListGetData, any>({
      path: `/api/User/OwnRoleList/${userId}`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags User
   * @name UserPagePost
   * @summary 获取用户分页列表
   * @request POST:/api/User/Page
   */
  userPagePost = (data: PageUserRequest, params: RequestParams = {}) =>
    this.http.request<UserPagePostData, any>({
      path: `/api/User/Page`,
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
   * @tags User
   * @name UserResetPwdPost
   * @summary 重置用户密码
   * @request POST:/api/User/ResetPwd
   */
  userResetPwdPost = (data: ResetPwdUserRequest, params: RequestParams = {}) =>
    this.http.request<UserResetPwdPostData, any>({
      path: `/api/User/ResetPwd`,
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
   * @tags User
   * @name UserSetStatusPost
   * @summary 设置用户状态
   * @request POST:/api/User/SetStatus
   */
  userSetStatusPost = (data: UserRequest, params: RequestParams = {}) =>
    this.http.request<UserSetStatusPostData, any>({
      path: `/api/User/SetStatus`,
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
   * @tags User
   * @name UserUpdatePost
   * @summary 更新用户
   * @request POST:/api/User/Update
   */
  userUpdatePost = (data: UpdateUserRequest, params: RequestParams = {}) =>
    this.http.request<UserUpdatePostData, any>({
      path: `/api/User/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
}

export const userAddPost = (...args: Parameters<InstanceType<typeof User>['userAddPost']>) => getAPI(User).userAddPost(...args);
export const userBaseInfoGet = (...args: Parameters<InstanceType<typeof User>['userBaseInfoGet']>) => getAPI(User).userBaseInfoGet(...args);
export const userBaseInfoPost = (...args: Parameters<InstanceType<typeof User>['userBaseInfoPost']>) => getAPI(User).userBaseInfoPost(...args);
export const userChangePwdPost = (...args: Parameters<InstanceType<typeof User>['userChangePwdPost']>) => getAPI(User).userChangePwdPost(...args);
export const userDeletePost = (...args: Parameters<InstanceType<typeof User>['userDeletePost']>) => getAPI(User).userDeletePost(...args);
export const userGrantRolePost = (...args: Parameters<InstanceType<typeof User>['userGrantRolePost']>) => getAPI(User).userGrantRolePost(...args);
export const userOwnRoleListGet = (...args: Parameters<InstanceType<typeof User>['userOwnRoleListGet']>) => getAPI(User).userOwnRoleListGet(...args);
export const userPagePost = (...args: Parameters<InstanceType<typeof User>['userPagePost']>) => getAPI(User).userPagePost(...args);
export const userResetPwdPost = (...args: Parameters<InstanceType<typeof User>['userResetPwdPost']>) => getAPI(User).userResetPwdPost(...args);
export const userSetStatusPost = (...args: Parameters<InstanceType<typeof User>['userSetStatusPost']>) => getAPI(User).userSetStatusPost(...args);
export const userUpdatePost = (...args: Parameters<InstanceType<typeof User>['userUpdatePost']>) => getAPI(User).userUpdatePost(...args);
