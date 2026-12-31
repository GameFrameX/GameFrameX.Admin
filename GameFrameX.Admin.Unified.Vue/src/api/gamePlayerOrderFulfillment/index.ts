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
  GamePlayerOrderFulfillmentActionRequest,
  GamePlayerOrderFulfillmentCompensatePostData,
  GamePlayerOrderFulfillmentDetailGetData,
  GamePlayerOrderFulfillmentExportPostData,
  GamePlayerOrderFulfillmentPagePostData,
  GamePlayerOrderFulfillmentPageRequest,
  GamePlayerOrderFulfillmentPageRequestDataExportRequest,
  GamePlayerOrderFulfillmentRefundPostData,
  GamePlayerOrderFulfillmentResendPostData,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GamePlayerOrderFulfillment<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags gamePlayerOrderFulfillment
   * @name GamePlayerOrderFulfillmentCompensatePost
   * @summary 人工补偿（高风险）。在订单上新建一条独立的补偿意图并立即投递；不改订单状态、不重复累充。 采购意图在途或重试耗尽时拒绝，后者应使用补发复位原意图。
   * @request POST:/api/gamePlayerOrderFulfillment/compensate
   */
  gamePlayerOrderFulfillmentCompensatePost = (
    data: GamePlayerOrderFulfillmentActionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerOrderFulfillmentCompensatePostData, any>({
      path: `/api/gamePlayerOrderFulfillment/compensate`,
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
   * @tags gamePlayerOrderFulfillment
   * @name GamePlayerOrderFulfillmentDetailGet
   * @summary 账本详情：强制校验当前应用成员身份、详情动作权限及有效区服归属，跨应用与损坏关联均按不存在返回 404。
   * @request GET:/api/gamePlayerOrderFulfillment/detail
   */
  gamePlayerOrderFulfillmentDetailGet = (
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
    this.http.request<GamePlayerOrderFulfillmentDetailGetData, any>({
      path: `/api/gamePlayerOrderFulfillment/detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gamePlayerOrderFulfillment
   * @name GamePlayerOrderFulfillmentExportPost
   * @summary 按当前应用的实时查看及导出权限读取账本（上限 1000 行；生成 Excel 文件）。
   * @request POST:/api/gamePlayerOrderFulfillment/export
   */
  gamePlayerOrderFulfillmentExportPost = (
    data: GamePlayerOrderFulfillmentPageRequestDataExportRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerOrderFulfillmentExportPostData, any>({
      path: `/api/gamePlayerOrderFulfillment/export`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gamePlayerOrderFulfillment
   * @name GamePlayerOrderFulfillmentPagePost
   * @summary 分页查询
   * @request POST:/api/gamePlayerOrderFulfillment/page
   */
  gamePlayerOrderFulfillmentPagePost = (
    data: GamePlayerOrderFulfillmentPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerOrderFulfillmentPagePostData, any>({
      path: `/api/gamePlayerOrderFulfillment/page`,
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
   * @tags gamePlayerOrderFulfillment
   * @name GamePlayerOrderFulfillmentRefundPost
   * @summary 退款扣除（高风险）。旧渠道已支付订单先走渠道退款，渠道成功后再登记退款并本地入账（未发放作废、已发放扣回）； 未付款订单跳过渠道直接作废。直连订单只登记退款发起并冻结未落定的采购意图，等待渠道确认。
   * @request POST:/api/gamePlayerOrderFulfillment/refund
   */
  gamePlayerOrderFulfillmentRefundPost = (
    data: GamePlayerOrderFulfillmentActionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerOrderFulfillmentRefundPostData, any>({
      path: `/api/gamePlayerOrderFulfillment/refund`,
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
   * @tags gamePlayerOrderFulfillment
   * @name GamePlayerOrderFulfillmentResendPost
   * @summary 重发 / 核对（高风险）。缺省为重发：只对可重投的待人工行（投递前置门失败、发送前失败耗尽）复位原意图并投递一次； 结果不明的行（待核对、投递中、超时未查到回执、回执不符）返回 GamePlayerOrderOperationErrorCode.FulfillmentOutcomeUnknown 且不改任何状态。 input.ReconcileOnly 为 true 时只按键查询回执、绝不投递，无论账本行处于什么状态。 动作结果由账本行状态决定，不按订单来源分流。
   * @request POST:/api/gamePlayerOrderFulfillment/resend
   */
  gamePlayerOrderFulfillmentResendPost = (
    data: GamePlayerOrderFulfillmentActionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerOrderFulfillmentResendPostData, any>({
      path: `/api/gamePlayerOrderFulfillment/resend`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
}

export const gamePlayerOrderFulfillmentCompensatePost = (...args: Parameters<InstanceType<typeof GamePlayerOrderFulfillment>['gamePlayerOrderFulfillmentCompensatePost']>) => getAPI(GamePlayerOrderFulfillment).gamePlayerOrderFulfillmentCompensatePost(...args);
export const gamePlayerOrderFulfillmentDetailGet = (...args: Parameters<InstanceType<typeof GamePlayerOrderFulfillment>['gamePlayerOrderFulfillmentDetailGet']>) => getAPI(GamePlayerOrderFulfillment).gamePlayerOrderFulfillmentDetailGet(...args);
export const gamePlayerOrderFulfillmentExportPost = (...args: Parameters<InstanceType<typeof GamePlayerOrderFulfillment>['gamePlayerOrderFulfillmentExportPost']>) => getAPI(GamePlayerOrderFulfillment).gamePlayerOrderFulfillmentExportPost(...args);
export const gamePlayerOrderFulfillmentPagePost = (...args: Parameters<InstanceType<typeof GamePlayerOrderFulfillment>['gamePlayerOrderFulfillmentPagePost']>) => getAPI(GamePlayerOrderFulfillment).gamePlayerOrderFulfillmentPagePost(...args);
export const gamePlayerOrderFulfillmentRefundPost = (...args: Parameters<InstanceType<typeof GamePlayerOrderFulfillment>['gamePlayerOrderFulfillmentRefundPost']>) => getAPI(GamePlayerOrderFulfillment).gamePlayerOrderFulfillmentRefundPost(...args);
export const gamePlayerOrderFulfillmentResendPost = (...args: Parameters<InstanceType<typeof GamePlayerOrderFulfillment>['gamePlayerOrderFulfillmentResendPost']>) => getAPI(GamePlayerOrderFulfillment).gamePlayerOrderFulfillmentResendPost(...args);
