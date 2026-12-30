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
  AddGameOrderEntityRequest,
  GameOrderDeletePostData,
  GameOrderDetailGetData,
  GameOrderExportPostData,
  GameOrderPagePostData,
  GameOrderSendPostData,
  GameOrderSummaryPostData,
  GameOrderUpdatePostData,
  PageGameOrderEntityRequest,
  PageGameOrderEntityRequestDataExportRequest,
  UpdateGameOrderEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameOrder<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags gameOrder
   * @name GameOrderDeletePost
   * @summary 删除
   * @request POST:/api/gameOrder/delete
   */
  gameOrderDeletePost = (data: BaseDeleteRequest, params: RequestParams = {}) =>
    this.http.request<GameOrderDeletePostData, any>({
      path: `/api/gameOrder/delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gameOrder
   * @name GameOrderDetailGet
   * @summary 详情与列表采用相同的有效区服归属，损坏父链、跨应用与不存在的订单统一隐藏。
   * @request GET:/api/gameOrder/detail
   */
  gameOrderDetailGet = (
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
    this.http.request<GameOrderDetailGetData, any>({
      path: `/api/gameOrder/detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gameOrder
   * @name GameOrderExportPost
   * @summary 按当前应用的订单查看权与独立导出权生成受控 Excel 导出文件并持久化文件记录（不提供静态直链）。
   * @request POST:/api/gameOrder/export
   */
  gameOrderExportPost = (
    data: PageGameOrderEntityRequestDataExportRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOrderExportPostData, any>({
      path: `/api/gameOrder/export`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gameOrder
   * @name GameOrderPagePost
   * @summary 分页查询
   * @request POST:/api/gameOrder/page
   */
  gameOrderPagePost = (
    data: PageGameOrderEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOrderPagePostData, any>({
      path: `/api/gameOrder/page`,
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
   * @tags gameOrder
   * @name GameOrderSendPost
   * @summary 游戏支付订单人工补发（高风险）。在订单上新建一条独立的补偿意图并立即投递，必须带操作人（当前登录 Admin）： 独立幂等键 + OperatorId 落账，不改动订单状态、不重复累加角色累充。采购意图在途或重试耗尽时拒绝。
   * @request POST:/api/gameOrder/send
   */
  gameOrderSendPost = (
    data: AddGameOrderEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOrderSendPostData, any>({
      path: `/api/gameOrder/send`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gameOrder
   * @name GameOrderSummaryPost
   * @summary 独立校验统计动作后，仅汇总当前应用有效区服的订单；区服筛选不扩大应用范围。
   * @request POST:/api/gameOrder/summary
   */
  gameOrderSummaryPost = (
    data: PageGameOrderEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOrderSummaryPostData, any>({
      path: `/api/gameOrder/summary`,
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
   * @tags gameOrder
   * @name GameOrderUpdatePost
   * @summary 更新
   * @request POST:/api/gameOrder/update
   */
  gameOrderUpdatePost = (
    data: UpdateGameOrderEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOrderUpdatePostData, any>({
      path: `/api/gameOrder/update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameOrderDeletePost = (...args: Parameters<InstanceType<typeof GameOrder>['gameOrderDeletePost']>) => getAPI(GameOrder).gameOrderDeletePost(...args);
export const gameOrderDetailGet = (...args: Parameters<InstanceType<typeof GameOrder>['gameOrderDetailGet']>) => getAPI(GameOrder).gameOrderDetailGet(...args);
export const gameOrderExportPost = (...args: Parameters<InstanceType<typeof GameOrder>['gameOrderExportPost']>) => getAPI(GameOrder).gameOrderExportPost(...args);
export const gameOrderPagePost = (...args: Parameters<InstanceType<typeof GameOrder>['gameOrderPagePost']>) => getAPI(GameOrder).gameOrderPagePost(...args);
export const gameOrderSendPost = (...args: Parameters<InstanceType<typeof GameOrder>['gameOrderSendPost']>) => getAPI(GameOrder).gameOrderSendPost(...args);
export const gameOrderSummaryPost = (...args: Parameters<InstanceType<typeof GameOrder>['gameOrderSummaryPost']>) => getAPI(GameOrder).gameOrderSummaryPost(...args);
export const gameOrderUpdatePost = (...args: Parameters<InstanceType<typeof GameOrder>['gameOrderUpdatePost']>) => getAPI(GameOrder).gameOrderUpdatePost(...args);
