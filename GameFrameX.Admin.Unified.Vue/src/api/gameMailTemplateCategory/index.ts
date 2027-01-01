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
  AddGameMailTemplateCategoryEntityRequest,
  GameMailTemplateCategoryAddPostData,
  GameMailTemplateCategoryDeletePostData,
  GameMailTemplateCategoryDetailGetData,
  GameMailTemplateCategoryPagePostData,
  GameMailTemplateCategorySelectPostData,
  GameMailTemplateCategorySelectStringPostData,
  GameMailTemplateCategoryUpdatePostData,
  PageGameMailTemplateCategoryEntityRequest,
  UpdateGameMailTemplateCategoryEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameMailTemplateCategory<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameMailTemplateCategory
   * @name GameMailTemplateCategoryAddPost
   * @summary 新增
   * @request POST:/api/GameMailTemplateCategory/Add
   */
  gameMailTemplateCategoryAddPost = (
    data: AddGameMailTemplateCategoryEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameMailTemplateCategoryAddPostData, any>({
      path: `/api/GameMailTemplateCategory/Add`,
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
   * @tags GameMailTemplateCategory
   * @name GameMailTemplateCategoryDeletePost
   * @summary 删除
   * @request POST:/api/GameMailTemplateCategory/Delete
   */
  gameMailTemplateCategoryDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameMailTemplateCategoryDeletePostData, any>({
      path: `/api/GameMailTemplateCategory/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameMailTemplateCategory
   * @name GameMailTemplateCategoryDetailGet
   * @summary 详情
   * @request GET:/api/GameMailTemplateCategory/Detail
   */
  gameMailTemplateCategoryDetailGet = (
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
    this.http.request<GameMailTemplateCategoryDetailGetData, any>({
      path: `/api/GameMailTemplateCategory/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameMailTemplateCategory
   * @name GameMailTemplateCategoryPagePost
   * @summary 分页查询
   * @request POST:/api/GameMailTemplateCategory/Page
   */
  gameMailTemplateCategoryPagePost = (
    data: PageGameMailTemplateCategoryEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameMailTemplateCategoryPagePostData, any>({
      path: `/api/GameMailTemplateCategory/Page`,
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
   * @tags GameMailTemplateCategory
   * @name GameMailTemplateCategorySelectPost
   * @summary 获取选择器列表
   * @request POST:/api/GameMailTemplateCategory/Select
   */
  gameMailTemplateCategorySelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameMailTemplateCategorySelectPostData, any>({
      path: `/api/GameMailTemplateCategory/Select`,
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
   * @tags GameMailTemplateCategory
   * @name GameMailTemplateCategorySelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/GameMailTemplateCategory/SelectString
   */
  gameMailTemplateCategorySelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameMailTemplateCategorySelectStringPostData, any>({
      path: `/api/GameMailTemplateCategory/SelectString`,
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
   * @tags GameMailTemplateCategory
   * @name GameMailTemplateCategoryUpdatePost
   * @summary 更新
   * @request POST:/api/GameMailTemplateCategory/Update
   */
  gameMailTemplateCategoryUpdatePost = (
    data: UpdateGameMailTemplateCategoryEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameMailTemplateCategoryUpdatePostData, any>({
      path: `/api/GameMailTemplateCategory/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameMailTemplateCategoryAddPost = (...args: Parameters<InstanceType<typeof GameMailTemplateCategory>['gameMailTemplateCategoryAddPost']>) => getAPI(GameMailTemplateCategory).gameMailTemplateCategoryAddPost(...args);
export const gameMailTemplateCategoryDeletePost = (...args: Parameters<InstanceType<typeof GameMailTemplateCategory>['gameMailTemplateCategoryDeletePost']>) => getAPI(GameMailTemplateCategory).gameMailTemplateCategoryDeletePost(...args);
export const gameMailTemplateCategoryDetailGet = (...args: Parameters<InstanceType<typeof GameMailTemplateCategory>['gameMailTemplateCategoryDetailGet']>) => getAPI(GameMailTemplateCategory).gameMailTemplateCategoryDetailGet(...args);
export const gameMailTemplateCategoryPagePost = (...args: Parameters<InstanceType<typeof GameMailTemplateCategory>['gameMailTemplateCategoryPagePost']>) => getAPI(GameMailTemplateCategory).gameMailTemplateCategoryPagePost(...args);
export const gameMailTemplateCategorySelectPost = (...args: Parameters<InstanceType<typeof GameMailTemplateCategory>['gameMailTemplateCategorySelectPost']>) => getAPI(GameMailTemplateCategory).gameMailTemplateCategorySelectPost(...args);
export const gameMailTemplateCategorySelectStringPost = (...args: Parameters<InstanceType<typeof GameMailTemplateCategory>['gameMailTemplateCategorySelectStringPost']>) => getAPI(GameMailTemplateCategory).gameMailTemplateCategorySelectStringPost(...args);
export const gameMailTemplateCategoryUpdatePost = (...args: Parameters<InstanceType<typeof GameMailTemplateCategory>['gameMailTemplateCategoryUpdatePost']>) => getAPI(GameMailTemplateCategory).gameMailTemplateCategoryUpdatePost(...args);
