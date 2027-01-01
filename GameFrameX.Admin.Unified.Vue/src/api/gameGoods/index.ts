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
  AddGameGoodsEntityRequest,
  GameGoodsAddPostData,
  GameGoodsDeletePostData,
  GameGoodsDetailGetData,
  GameGoodsPagePostData,
  GameGoodsSelectPostData,
  GameGoodsSelectStringPostData,
  GameGoodsUpdatePostData,
  PageGameGoodsEntityRequest,
  UpdateGameGoodsEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameGoods<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameGoods
   * @name GameGoodsAddPost
   * @summary 新增
   * @request POST:/api/GameGoods/Add
   */
  gameGoodsAddPost = (
    data: AddGameGoodsEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameGoodsAddPostData, any>({
      path: `/api/GameGoods/Add`,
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
   * @tags GameGoods
   * @name GameGoodsDeletePost
   * @summary 删除
   * @request POST:/api/GameGoods/Delete
   */
  gameGoodsDeletePost = (data: BaseDeleteRequest, params: RequestParams = {}) =>
    this.http.request<GameGoodsDeletePostData, any>({
      path: `/api/GameGoods/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameGoods
   * @name GameGoodsDetailGet
   * @summary 详情
   * @request GET:/api/GameGoods/Detail
   */
  gameGoodsDetailGet = (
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
    this.http.request<GameGoodsDetailGetData, any>({
      path: `/api/GameGoods/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameGoods
   * @name GameGoodsPagePost
   * @summary 分页查询
   * @request POST:/api/GameGoods/Page
   */
  gameGoodsPagePost = (
    data: PageGameGoodsEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameGoodsPagePostData, any>({
      path: `/api/GameGoods/Page`,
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
   * @tags GameGoods
   * @name GameGoodsSelectPost
   * @summary 获取选择器列表
   * @request POST:/api/GameGoods/Select
   */
  gameGoodsSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameGoodsSelectPostData, any>({
      path: `/api/GameGoods/Select`,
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
   * @tags GameGoods
   * @name GameGoodsSelectStringPost
   * @summary 获取物品选择列表（含分类信息）
   * @request POST:/api/GameGoods/SelectString
   */
  gameGoodsSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameGoodsSelectStringPostData, any>({
      path: `/api/GameGoods/SelectString`,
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
   * @tags GameGoods
   * @name GameGoodsUpdatePost
   * @summary 更新
   * @request POST:/api/GameGoods/Update
   */
  gameGoodsUpdatePost = (
    data: UpdateGameGoodsEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameGoodsUpdatePostData, any>({
      path: `/api/GameGoods/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameGoodsAddPost = (...args: Parameters<InstanceType<typeof GameGoods>['gameGoodsAddPost']>) => getAPI(GameGoods).gameGoodsAddPost(...args);
export const gameGoodsDeletePost = (...args: Parameters<InstanceType<typeof GameGoods>['gameGoodsDeletePost']>) => getAPI(GameGoods).gameGoodsDeletePost(...args);
export const gameGoodsDetailGet = (...args: Parameters<InstanceType<typeof GameGoods>['gameGoodsDetailGet']>) => getAPI(GameGoods).gameGoodsDetailGet(...args);
export const gameGoodsPagePost = (...args: Parameters<InstanceType<typeof GameGoods>['gameGoodsPagePost']>) => getAPI(GameGoods).gameGoodsPagePost(...args);
export const gameGoodsSelectPost = (...args: Parameters<InstanceType<typeof GameGoods>['gameGoodsSelectPost']>) => getAPI(GameGoods).gameGoodsSelectPost(...args);
export const gameGoodsSelectStringPost = (...args: Parameters<InstanceType<typeof GameGoods>['gameGoodsSelectStringPost']>) => getAPI(GameGoods).gameGoodsSelectStringPost(...args);
export const gameGoodsUpdatePost = (...args: Parameters<InstanceType<typeof GameGoods>['gameGoodsUpdatePost']>) => getAPI(GameGoods).gameGoodsUpdatePost(...args);
