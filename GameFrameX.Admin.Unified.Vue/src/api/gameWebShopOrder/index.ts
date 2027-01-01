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
  AddGameWebShopOrderEntityRequest,
  BaseUpdateRequest,
  GameWebShopOrderAddPostData,
  GameWebShopOrderDeletePostData,
  GameWebShopOrderDetailGetData,
  GameWebShopOrderPagePostData,
  GameWebShopOrderRedoPostData,
  GameWebShopOrderSelectPostData,
  GameWebShopOrderSelectStringPostData,
  GameWebShopOrderUpdatePostData,
  PageGameWebShopOrderEntityRequest,
  UpdateGameWebShopOrderEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameWebShopOrder<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameWebShopOrder
   * @name GameWebShopOrderAddPost
   * @summary 新增
   * @request POST:/api/GameWebShopOrder/Add
   */
  gameWebShopOrderAddPost = (
    data: AddGameWebShopOrderEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameWebShopOrderAddPostData, any>({
      path: `/api/GameWebShopOrder/Add`,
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
   * @tags GameWebShopOrder
   * @name GameWebShopOrderDeletePost
   * @summary 删除
   * @request POST:/api/GameWebShopOrder/Delete
   */
  gameWebShopOrderDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameWebShopOrderDeletePostData, any>({
      path: `/api/GameWebShopOrder/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameWebShopOrder
   * @name GameWebShopOrderDetailGet
   * @summary 详情
   * @request GET:/api/GameWebShopOrder/Detail
   */
  gameWebShopOrderDetailGet = (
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
    this.http.request<GameWebShopOrderDetailGetData, any>({
      path: `/api/GameWebShopOrder/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameWebShopOrder
   * @name GameWebShopOrderPagePost
   * @summary 分页查询
   * @request POST:/api/GameWebShopOrder/Page
   */
  gameWebShopOrderPagePost = (
    data: PageGameWebShopOrderEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameWebShopOrderPagePostData, any>({
      path: `/api/GameWebShopOrder/Page`,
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
   * @tags GameWebShopOrder
   * @name GameWebShopOrderRedoPost
   * @summary 失败单补发的薄适配：事务内读取失败单、校验父链与版本，按侧表 `OrderId`（订单公开单号，应用内唯一）找到关联订单及其 采购发放账本行，再调用与账本页「重发」同一服务方法；成功后条件更新「已补发」。无关联订单或无采购账本行时返回稳定业务错误， 指向玩家订单履约页处理。本方法不直接请求游戏服。
   * @request POST:/api/GameWebShopOrder/Redo
   */
  gameWebShopOrderRedoPost = (
    data: BaseUpdateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameWebShopOrderRedoPostData, any>({
      path: `/api/GameWebShopOrder/Redo`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameWebShopOrder
   * @name GameWebShopOrderSelectPost
   * @summary 获取选择器列表
   * @request POST:/api/GameWebShopOrder/Select
   */
  gameWebShopOrderSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameWebShopOrderSelectPostData, any>({
      path: `/api/GameWebShopOrder/Select`,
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
   * @tags GameWebShopOrder
   * @name GameWebShopOrderSelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/GameWebShopOrder/SelectString
   */
  gameWebShopOrderSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameWebShopOrderSelectStringPostData, any>({
      path: `/api/GameWebShopOrder/SelectString`,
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
   * @tags GameWebShopOrder
   * @name GameWebShopOrderUpdatePost
   * @summary 更新
   * @request POST:/api/GameWebShopOrder/Update
   */
  gameWebShopOrderUpdatePost = (
    data: UpdateGameWebShopOrderEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameWebShopOrderUpdatePostData, any>({
      path: `/api/GameWebShopOrder/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameWebShopOrderAddPost = (...args: Parameters<InstanceType<typeof GameWebShopOrder>['gameWebShopOrderAddPost']>) => getAPI(GameWebShopOrder).gameWebShopOrderAddPost(...args);
export const gameWebShopOrderDeletePost = (...args: Parameters<InstanceType<typeof GameWebShopOrder>['gameWebShopOrderDeletePost']>) => getAPI(GameWebShopOrder).gameWebShopOrderDeletePost(...args);
export const gameWebShopOrderDetailGet = (...args: Parameters<InstanceType<typeof GameWebShopOrder>['gameWebShopOrderDetailGet']>) => getAPI(GameWebShopOrder).gameWebShopOrderDetailGet(...args);
export const gameWebShopOrderPagePost = (...args: Parameters<InstanceType<typeof GameWebShopOrder>['gameWebShopOrderPagePost']>) => getAPI(GameWebShopOrder).gameWebShopOrderPagePost(...args);
export const gameWebShopOrderRedoPost = (...args: Parameters<InstanceType<typeof GameWebShopOrder>['gameWebShopOrderRedoPost']>) => getAPI(GameWebShopOrder).gameWebShopOrderRedoPost(...args);
export const gameWebShopOrderSelectPost = (...args: Parameters<InstanceType<typeof GameWebShopOrder>['gameWebShopOrderSelectPost']>) => getAPI(GameWebShopOrder).gameWebShopOrderSelectPost(...args);
export const gameWebShopOrderSelectStringPost = (...args: Parameters<InstanceType<typeof GameWebShopOrder>['gameWebShopOrderSelectStringPost']>) => getAPI(GameWebShopOrder).gameWebShopOrderSelectStringPost(...args);
export const gameWebShopOrderUpdatePost = (...args: Parameters<InstanceType<typeof GameWebShopOrder>['gameWebShopOrderUpdatePost']>) => getAPI(GameWebShopOrder).gameWebShopOrderUpdatePost(...args);
