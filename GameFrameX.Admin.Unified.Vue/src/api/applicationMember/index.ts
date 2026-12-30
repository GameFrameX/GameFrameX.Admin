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
  ApplicationGrantableRolesRequest,
  ApplicationMemberChangeRequest,
  ApplicationMemberGrantPostData,
  ApplicationMemberGrantableRolesPostData,
  ApplicationMemberPagePostData,
  ApplicationMemberRevokePostData,
  PageApplicationMemberRequest,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class ApplicationMember<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * @description Grants application member roles. Only the specified application is affected; the role set is validated as a whole and any invalid role rejects the whole batch without writing rows. Repeated grants are idempotent. 归属判定：操作者必须是目标应用的应用管理员，平台身份（含超级管理员）不授予成员管理权。 可委派范围：应用管理员在本应用内拥有全部动作，可授予任何仍然有效的应用角色模板，包括其本人未持有的较低权限模板；非管理员成员不能授予。
   *
   * @tags applicationMember
   * @name ApplicationMemberGrantPost
   * @summary 授予应用成员角色。只影响指定应用；角色集合整批校验，任一角色不合法则整批拒绝、不写入任何行。重复授予幂等。
   * @request POST:/api/applicationMember/grant
   */
  applicationMemberGrantPost = (
    data: ApplicationMemberChangeRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<ApplicationMemberGrantPostData, any>({
      path: `/api/applicationMember/grant`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * @description 按请求体的应用校验有效管理员身份；平台身份不扩大模板委派权限。候选与授予使用相同的模板有效性规则，授予时再次校验。
   *
   * @tags applicationMember
   * @name ApplicationMemberGrantableRolesPost
   * @summary 查询目标应用管理员可委派的启用应用模板，只返回模板标识与名称，不包含成员或其他应用信息。
   * @request POST:/api/applicationMember/grantableRoles
   */
  applicationMemberGrantableRolesPost = (
    data: ApplicationGrantableRolesRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<ApplicationMemberGrantableRolesPostData, any>({
      path: `/api/applicationMember/grantableRoles`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * @description Pages the members of an application. Only administrators of the target application may view them; members of other applications stay invisible. 统计口径：只统计仍然有效的成员关系——账号已删除或停用、角色模板已删除或停用的条目不出现在列表和总数中。
   *
   * @tags applicationMember
   * @name ApplicationMemberPagePost
   * @summary 分页查询应用成员。只有目标应用的应用管理员可以查看，其他应用的成员不可见。
   * @request POST:/api/applicationMember/page
   */
  applicationMemberPagePost = (
    data: PageApplicationMemberRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<ApplicationMemberPagePostData, any>({
      path: `/api/applicationMember/page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * @description Revokes application member roles. Only the account's memberships in the specified application are deleted; the account itself and its grants in other applications are untouched. An empty role set revokes every role. 归属判定：操作者必须是目标应用的应用管理员，平台身份（含超级管理员）不授予成员管理权。
   *
   * @tags applicationMember
   * @name ApplicationMemberRevokePost
   * @summary 撤销应用成员角色。只删除该账号在指定应用的成员关系，不影响账号本体与其他应用的授权；角色集合为空表示撤销全部角色。
   * @request POST:/api/applicationMember/revoke
   */
  applicationMemberRevokePost = (
    data: ApplicationMemberChangeRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<ApplicationMemberRevokePostData, any>({
      path: `/api/applicationMember/revoke`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
}

export const applicationMemberGrantPost = (...args: Parameters<InstanceType<typeof ApplicationMember>['applicationMemberGrantPost']>) => getAPI(ApplicationMember).applicationMemberGrantPost(...args);
export const applicationMemberGrantableRolesPost = (...args: Parameters<InstanceType<typeof ApplicationMember>['applicationMemberGrantableRolesPost']>) => getAPI(ApplicationMember).applicationMemberGrantableRolesPost(...args);
export const applicationMemberPagePost = (...args: Parameters<InstanceType<typeof ApplicationMember>['applicationMemberPagePost']>) => getAPI(ApplicationMember).applicationMemberPagePost(...args);
export const applicationMemberRevokePost = (...args: Parameters<InstanceType<typeof ApplicationMember>['applicationMemberRevokePost']>) => getAPI(ApplicationMember).applicationMemberRevokePost(...args);
