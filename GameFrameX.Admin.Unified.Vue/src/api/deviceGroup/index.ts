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
  AddDeviceGroupRequest,
  DeviceGroupAddPostData,
  DeviceGroupDeletePostData,
  DeviceGroupDetailGetData,
  DeviceGroupPagePostData,
  DeviceGroupRequest,
  DeviceGroupSelectPostData,
  DeviceGroupSelectStringPostData,
  DeviceGroupUpdatePostData,
  UpdateDeviceGroupRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class DeviceGroup<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags DeviceGroup
   * @name DeviceGroupAddPost
   * @summary 增加设备码分组
   * @request POST:/api/DeviceGroup/Add
   */
  deviceGroupAddPost = (
    data: AddDeviceGroupRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<DeviceGroupAddPostData, any>({
      path: `/api/DeviceGroup/Add`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags DeviceGroup
   * @name DeviceGroupDeletePost
   * @summary 删除
   * @request POST:/api/DeviceGroup/Delete
   */
  deviceGroupDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<DeviceGroupDeletePostData, any>({
      path: `/api/DeviceGroup/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags DeviceGroup
   * @name DeviceGroupDetailGet
   * @summary 详情
   * @request GET:/api/DeviceGroup/Detail
   */
  deviceGroupDetailGet = (
    query: {
      /**
       * @format int64
       * @min 1
       * @max 9223372036854776000
       */
      id: number;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<DeviceGroupDetailGetData, any>({
      path: `/api/DeviceGroup/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags DeviceGroup
   * @name DeviceGroupPagePost
   * @summary 分页查询
   * @request POST:/api/DeviceGroup/Page
   */
  deviceGroupPagePost = (
    data: DeviceGroupRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<DeviceGroupPagePostData, any>({
      path: `/api/DeviceGroup/Page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags DeviceGroup
   * @name DeviceGroupSelectPost
   * @summary 获取主库选择器列表。
   * @request POST:/api/DeviceGroup/Select
   */
  deviceGroupSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<DeviceGroupSelectPostData, any>({
      path: `/api/DeviceGroup/Select`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags DeviceGroup
   * @name DeviceGroupSelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/DeviceGroup/SelectString
   */
  deviceGroupSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<DeviceGroupSelectStringPostData, any>({
      path: `/api/DeviceGroup/SelectString`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags DeviceGroup
   * @name DeviceGroupUpdatePost
   * @summary 更新
   * @request POST:/api/DeviceGroup/Update
   */
  deviceGroupUpdatePost = (
    data: UpdateDeviceGroupRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<DeviceGroupUpdatePostData, any>({
      path: `/api/DeviceGroup/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const deviceGroupAddPost = (...args: Parameters<InstanceType<typeof DeviceGroup>['deviceGroupAddPost']>) => getAPI(DeviceGroup).deviceGroupAddPost(...args);
export const deviceGroupDeletePost = (...args: Parameters<InstanceType<typeof DeviceGroup>['deviceGroupDeletePost']>) => getAPI(DeviceGroup).deviceGroupDeletePost(...args);
export const deviceGroupDetailGet = (...args: Parameters<InstanceType<typeof DeviceGroup>['deviceGroupDetailGet']>) => getAPI(DeviceGroup).deviceGroupDetailGet(...args);
export const deviceGroupPagePost = (...args: Parameters<InstanceType<typeof DeviceGroup>['deviceGroupPagePost']>) => getAPI(DeviceGroup).deviceGroupPagePost(...args);
export const deviceGroupSelectPost = (...args: Parameters<InstanceType<typeof DeviceGroup>['deviceGroupSelectPost']>) => getAPI(DeviceGroup).deviceGroupSelectPost(...args);
export const deviceGroupSelectStringPost = (...args: Parameters<InstanceType<typeof DeviceGroup>['deviceGroupSelectStringPost']>) => getAPI(DeviceGroup).deviceGroupSelectStringPost(...args);
export const deviceGroupUpdatePost = (...args: Parameters<InstanceType<typeof DeviceGroup>['deviceGroupUpdatePost']>) => getAPI(DeviceGroup).deviceGroupUpdatePost(...args);
