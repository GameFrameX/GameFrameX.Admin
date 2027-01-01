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
  LoginRequest,
  SetupSuperAdminPasswordRequest,
  SwaggerCheckUrlPostData,
  SwaggerSubmitUrlPostData,
  SwaggerSubmitUrlPostPayload,
  SystemAuthCaptchaGetData,
  SystemAuthLoginConfigGetData,
  SystemAuthLoginPostData,
  SystemAuthLogoutPostData,
  SystemAuthRefreshTokenGetData,
  SystemAuthSetupSuperAdminPasswordPostData,
  SystemAuthUserInfoGetData,
  SystemAuthWatermarkConfigGetData,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class SystemAuth<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags SystemAuth
   * @name SystemAuthCaptchaGet
   * @summary 获取验证码
   * @request GET:/api/SystemAuth/Captcha
   */
  systemAuthCaptchaGet = (params: RequestParams = {}) =>
    this.http.request<SystemAuthCaptchaGetData, any>({
      path: `/api/SystemAuth/Captcha`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * @description 首次安装时通过初始化配置或首装向导设置超级管理员密码。
   *
   * @tags SystemAuth
   * @name SystemAuthLoginPost
   * @summary 账号密码登录
   * @request POST:/api/SystemAuth/Login
   */
  systemAuthLoginPost = (data: LoginRequest, params: RequestParams = {}) =>
    this.http.request<SystemAuthLoginPostData, any>({
      path: `/api/SystemAuth/Login`,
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
   * @tags SystemAuth
   * @name SystemAuthLoginConfigGet
   * @summary 获取登录配置
   * @request GET:/api/SystemAuth/LoginConfig
   */
  systemAuthLoginConfigGet = (params: RequestParams = {}) =>
    this.http.request<SystemAuthLoginConfigGetData, any>({
      path: `/api/SystemAuth/LoginConfig`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemAuth
   * @name SystemAuthLogoutPost
   * @summary 退出系统
   * @request POST:/api/SystemAuth/Logout
   */
  systemAuthLogoutPost = (params: RequestParams = {}) =>
    this.http.request<SystemAuthLogoutPostData, any>({
      path: `/api/SystemAuth/Logout`,
      method: "POST",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemAuth
   * @name SystemAuthRefreshTokenGet
   * @summary 获取刷新Token
   * @request GET:/api/SystemAuth/RefreshToken
   */
  systemAuthRefreshTokenGet = (
    query?: {
      accessToken?: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<SystemAuthRefreshTokenGetData, any>({
      path: `/api/SystemAuth/RefreshToken`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemAuth
   * @name SystemAuthSetupSuperAdminPasswordPost
   * @summary 平台超管首装密码初始化：仅在密码未配置窗口内可用，设置成功即自动登录。 fail-closed：密码一旦配置（向导设置或环境变量注入）该端点永久拒绝； 条件更新（WHERE password_configured = false）保证并发竞速只有一票生效。
   * @request POST:/api/SystemAuth/SetupSuperAdminPassword
   */
  systemAuthSetupSuperAdminPasswordPost = (
    data: SetupSuperAdminPasswordRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemAuthSetupSuperAdminPasswordPostData, any>({
      path: `/api/SystemAuth/SetupSuperAdminPassword`,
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
   * @tags SystemAuth
   * @name SystemAuthUserInfoGet
   * @summary 获取登录账号
   * @request GET:/api/SystemAuth/UserInfo
   */
  systemAuthUserInfoGet = (params: RequestParams = {}) =>
    this.http.request<SystemAuthUserInfoGetData, any>({
      path: `/api/SystemAuth/UserInfo`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemAuth
   * @name SystemAuthWatermarkConfigGet
   * @summary 获取水印配置
   * @request GET:/api/SystemAuth/WatermarkConfig
   */
  systemAuthWatermarkConfigGet = (params: RequestParams = {}) =>
    this.http.request<SystemAuthWatermarkConfigGetData, any>({
      path: `/api/SystemAuth/WatermarkConfig`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemAuth
   * @name SwaggerCheckUrlPost
   * @summary Swagger登录检查
   * @request POST:/swagger/checkUrl
   */
  swaggerCheckUrlPost = (params: RequestParams = {}) =>
    this.http.request<SwaggerCheckUrlPostData, any>({
      path: `/swagger/checkUrl`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemAuth
   * @name SwaggerSubmitUrlPost
   * @summary Swagger登录提交
   * @request POST:/swagger/submitUrl
   */
  swaggerSubmitUrlPost = (
    data: SwaggerSubmitUrlPostPayload,
    params: RequestParams = {},
  ) =>
    this.http.request<SwaggerSubmitUrlPostData, any>({
      path: `/swagger/submitUrl`,
      method: "POST",
      body: data,
      type: ContentType.FormData,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
}

export const systemAuthCaptchaGet = (...args: Parameters<InstanceType<typeof SystemAuth>['systemAuthCaptchaGet']>) => getAPI(SystemAuth).systemAuthCaptchaGet(...args);
export const systemAuthLoginPost = (...args: Parameters<InstanceType<typeof SystemAuth>['systemAuthLoginPost']>) => getAPI(SystemAuth).systemAuthLoginPost(...args);
export const systemAuthLoginConfigGet = (...args: Parameters<InstanceType<typeof SystemAuth>['systemAuthLoginConfigGet']>) => getAPI(SystemAuth).systemAuthLoginConfigGet(...args);
export const systemAuthLogoutPost = (...args: Parameters<InstanceType<typeof SystemAuth>['systemAuthLogoutPost']>) => getAPI(SystemAuth).systemAuthLogoutPost(...args);
export const systemAuthRefreshTokenGet = (...args: Parameters<InstanceType<typeof SystemAuth>['systemAuthRefreshTokenGet']>) => getAPI(SystemAuth).systemAuthRefreshTokenGet(...args);
export const systemAuthSetupSuperAdminPasswordPost = (...args: Parameters<InstanceType<typeof SystemAuth>['systemAuthSetupSuperAdminPasswordPost']>) => getAPI(SystemAuth).systemAuthSetupSuperAdminPasswordPost(...args);
export const systemAuthUserInfoGet = (...args: Parameters<InstanceType<typeof SystemAuth>['systemAuthUserInfoGet']>) => getAPI(SystemAuth).systemAuthUserInfoGet(...args);
export const systemAuthWatermarkConfigGet = (...args: Parameters<InstanceType<typeof SystemAuth>['systemAuthWatermarkConfigGet']>) => getAPI(SystemAuth).systemAuthWatermarkConfigGet(...args);
export const swaggerCheckUrlPost = (...args: Parameters<InstanceType<typeof SystemAuth>['swaggerCheckUrlPost']>) => getAPI(SystemAuth).swaggerCheckUrlPost(...args);
export const swaggerSubmitUrlPost = (...args: Parameters<InstanceType<typeof SystemAuth>['swaggerSubmitUrlPost']>) => getAPI(SystemAuth).swaggerSubmitUrlPost(...args);
