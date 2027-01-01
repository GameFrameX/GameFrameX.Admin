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
  GamePlayerOrderDeletePostData,
  GamePlayerOrderDetailGetData,
  GamePlayerOrderExportPostData,
  GamePlayerOrderPagePostData,
  GamePlayerOrderPageRequest,
  GamePlayerOrderPageRequestDataExportRequest,
  GamePlayerOrderSendPostData,
  GamePlayerOrderSendRequest,
  GamePlayerOrderSummaryPostData,
  GamePlayerOrderUpdatePostData,
  GamePlayerOrderUpdateRequest,
} from "./types";
import {
  BaseDeleteRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GamePlayerOrder<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GamePlayerOrder
   * @name GamePlayerOrderDeletePost
   * @summary 删除
   * @request POST:/api/GamePlayerOrder/Delete
   */
  gamePlayerOrderDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerOrderDeletePostData, any>({
      path: `/api/GamePlayerOrder/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePlayerOrder
   * @name GamePlayerOrderDetailGet
   * @summary 详情与列表采用相同的有效区服归属，损坏父链、跨应用与不存在的订单统一隐藏。
   * @request GET:/api/GamePlayerOrder/Detail
   */
  gamePlayerOrderDetailGet = (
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
    this.http.request<GamePlayerOrderDetailGetData, any>({
      path: `/api/GamePlayerOrder/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePlayerOrder
   * @name GamePlayerOrderExportPost
   * @summary 按当前应用的订单查看权与独立导出权生成受控 Excel 导出文件并持久化文件记录（不提供静态直链）。
   * @request POST:/api/GamePlayerOrder/Export
   */
  gamePlayerOrderExportPost = (
    data: GamePlayerOrderPageRequestDataExportRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerOrderExportPostData, any>({
      path: `/api/GamePlayerOrder/Export`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePlayerOrder
   * @name GamePlayerOrderPagePost
   * @summary 分页查询
   * @request POST:/api/GamePlayerOrder/Page
   */
  gamePlayerOrderPagePost = (
    data: GamePlayerOrderPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerOrderPagePostData, any>({
      path: `/api/GamePlayerOrder/Page`,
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
   * @tags GamePlayerOrder
   * @name GamePlayerOrderSendPost
   * @summary 游戏支付订单人工补发（高风险）。在订单上新建一条独立的补偿意图并立即投递，必须带操作人（当前登录 Admin）： 独立幂等键 + OperatorId 落账，不改动订单状态、不重复累加角色累充。采购意图在途或重试耗尽时拒绝。
   * @request POST:/api/GamePlayerOrder/Send
   */
  gamePlayerOrderSendPost = (
    data: GamePlayerOrderSendRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerOrderSendPostData, any>({
      path: `/api/GamePlayerOrder/Send`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePlayerOrder
   * @name GamePlayerOrderSummaryPost
   * @summary 独立校验统计动作后，仅汇总当前应用有效区服的订单；区服筛选不扩大应用范围。
   * @request POST:/api/GamePlayerOrder/Summary
   */
  gamePlayerOrderSummaryPost = (
    data: GamePlayerOrderPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerOrderSummaryPostData, any>({
      path: `/api/GamePlayerOrder/Summary`,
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
   * @tags GamePlayerOrder
   * @name GamePlayerOrderUpdatePost
   * @summary 更新
   * @request POST:/api/GamePlayerOrder/Update
   */
  gamePlayerOrderUpdatePost = (
    data: GamePlayerOrderUpdateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerOrderUpdatePostData, any>({
      path: `/api/GamePlayerOrder/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gamePlayerOrderDeletePost = (...args: Parameters<InstanceType<typeof GamePlayerOrder>['gamePlayerOrderDeletePost']>) => getAPI(GamePlayerOrder).gamePlayerOrderDeletePost(...args);
export const gamePlayerOrderDetailGet = (...args: Parameters<InstanceType<typeof GamePlayerOrder>['gamePlayerOrderDetailGet']>) => getAPI(GamePlayerOrder).gamePlayerOrderDetailGet(...args);
export const gamePlayerOrderExportPost = (...args: Parameters<InstanceType<typeof GamePlayerOrder>['gamePlayerOrderExportPost']>) => getAPI(GamePlayerOrder).gamePlayerOrderExportPost(...args);
export const gamePlayerOrderPagePost = (...args: Parameters<InstanceType<typeof GamePlayerOrder>['gamePlayerOrderPagePost']>) => getAPI(GamePlayerOrder).gamePlayerOrderPagePost(...args);
export const gamePlayerOrderSendPost = (...args: Parameters<InstanceType<typeof GamePlayerOrder>['gamePlayerOrderSendPost']>) => getAPI(GamePlayerOrder).gamePlayerOrderSendPost(...args);
export const gamePlayerOrderSummaryPost = (...args: Parameters<InstanceType<typeof GamePlayerOrder>['gamePlayerOrderSummaryPost']>) => getAPI(GamePlayerOrder).gamePlayerOrderSummaryPost(...args);
export const gamePlayerOrderUpdatePost = (...args: Parameters<InstanceType<typeof GamePlayerOrder>['gamePlayerOrderUpdatePost']>) => getAPI(GamePlayerOrder).gamePlayerOrderUpdatePost(...args);
