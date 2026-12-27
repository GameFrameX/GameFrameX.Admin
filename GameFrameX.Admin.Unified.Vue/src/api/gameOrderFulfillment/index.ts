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
  FulfillmentActionRequest,
  GameOrderFulfillmentAddPostData,
  GameOrderFulfillmentCompensatePostData,
  GameOrderFulfillmentDetailGetData,
  GameOrderFulfillmentExportPostData,
  GameOrderFulfillmentPagePostData,
  GameOrderFulfillmentRefundPostData,
  GameOrderFulfillmentResendPostData,
  GameOrderFulfillmentUpdatePostData,
  PageGameOrderFulfillmentEntityRequest,
  UpdateGameOrderFulfillmentEntityRequest,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/axiosUtils";

export class GameOrderFulfillment<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags gameOrderFulfillment
   * @name GameOrderFulfillmentAddPost
   * @summary 新增
   * @request POST:/api/gameOrderFulfillment/add
   */
  gameOrderFulfillmentAddPost = (
    data: FulfillmentActionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOrderFulfillmentAddPostData, any>({
      path: `/api/gameOrderFulfillment/add`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags gameOrderFulfillment
   * @name GameOrderFulfillmentCompensatePost
   * @summary 人工补偿（高风险）。在订单上新建一条独立的补偿意图并立即投递；不改订单状态、不重复累充。 采购意图在途或重试耗尽时拒绝，后者应使用补发复位原意图。
   * @request POST:/api/gameOrderFulfillment/compensate
   */
  gameOrderFulfillmentCompensatePost = (
    data: FulfillmentActionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOrderFulfillmentCompensatePostData, any>({
      path: `/api/gameOrderFulfillment/compensate`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags gameOrderFulfillment
   * @name GameOrderFulfillmentDetailGet
   * @summary 账本详情：强制校验当前应用成员身份、详情动作权限及有效区服归属，跨应用与损坏关联均按不存在返回 404。
   * @request GET:/api/gameOrderFulfillment/detail
   */
  gameOrderFulfillmentDetailGet = (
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
    this.http.request<GameOrderFulfillmentDetailGetData, any>({
      path: `/api/gameOrderFulfillment/detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags gameOrderFulfillment
   * @name GameOrderFulfillmentExportPost
   * @summary 按当前应用的实时查看及导出权限读取账本（上限 1000 行；文件化由前端处理）。
   * @request POST:/api/gameOrderFulfillment/export
   */
  gameOrderFulfillmentExportPost = (
    data: PageGameOrderFulfillmentEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOrderFulfillmentExportPostData, any>({
      path: `/api/gameOrderFulfillment/export`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags gameOrderFulfillment
   * @name GameOrderFulfillmentPagePost
   * @summary 分页查询
   * @request POST:/api/gameOrderFulfillment/page
   */
  gameOrderFulfillmentPagePost = (
    data: PageGameOrderFulfillmentEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOrderFulfillmentPagePostData, any>({
      path: `/api/gameOrderFulfillment/page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags gameOrderFulfillment
   * @name GameOrderFulfillmentRefundPost
   * @summary 退款扣除（高风险）。旧渠道已支付订单先走渠道退款，渠道成功后再登记退款并本地入账（未发放作废、已发放扣回）； 未付款订单跳过渠道直接作废。直连订单只登记退款发起并冻结未落定的采购意图，等待渠道确认。
   * @request POST:/api/gameOrderFulfillment/refund
   */
  gameOrderFulfillmentRefundPost = (
    data: FulfillmentActionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOrderFulfillmentRefundPostData, any>({
      path: `/api/gameOrderFulfillment/refund`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags gameOrderFulfillment
   * @name GameOrderFulfillmentResendPost
   * @summary 重新发货（高风险）。重试耗尽转人工的发放意图复位后立即投递一次；待核对或投递中租约过期的意图立即按键核对回执。 动作结果由账本行状态决定，不按订单来源分流。
   * @request POST:/api/gameOrderFulfillment/resend
   */
  gameOrderFulfillmentResendPost = (
    data: FulfillmentActionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOrderFulfillmentResendPostData, any>({
      path: `/api/gameOrderFulfillment/resend`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
    });
  /**
   * No description
   *
   * @tags gameOrderFulfillment
   * @name GameOrderFulfillmentUpdatePost
   * @summary 更新
   * @request POST:/api/gameOrderFulfillment/update
   */
  gameOrderFulfillmentUpdatePost = (
    data: UpdateGameOrderFulfillmentEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOrderFulfillmentUpdatePostData, any>({
      path: `/api/gameOrderFulfillment/update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
    });
}

export const gameOrderFulfillmentAddPost = (...args: Parameters<InstanceType<typeof GameOrderFulfillment>['gameOrderFulfillmentAddPost']>) => getAPI(GameOrderFulfillment).gameOrderFulfillmentAddPost(...args);
export const gameOrderFulfillmentCompensatePost = (...args: Parameters<InstanceType<typeof GameOrderFulfillment>['gameOrderFulfillmentCompensatePost']>) => getAPI(GameOrderFulfillment).gameOrderFulfillmentCompensatePost(...args);
export const gameOrderFulfillmentDetailGet = (...args: Parameters<InstanceType<typeof GameOrderFulfillment>['gameOrderFulfillmentDetailGet']>) => getAPI(GameOrderFulfillment).gameOrderFulfillmentDetailGet(...args);
export const gameOrderFulfillmentExportPost = (...args: Parameters<InstanceType<typeof GameOrderFulfillment>['gameOrderFulfillmentExportPost']>) => getAPI(GameOrderFulfillment).gameOrderFulfillmentExportPost(...args);
export const gameOrderFulfillmentPagePost = (...args: Parameters<InstanceType<typeof GameOrderFulfillment>['gameOrderFulfillmentPagePost']>) => getAPI(GameOrderFulfillment).gameOrderFulfillmentPagePost(...args);
export const gameOrderFulfillmentRefundPost = (...args: Parameters<InstanceType<typeof GameOrderFulfillment>['gameOrderFulfillmentRefundPost']>) => getAPI(GameOrderFulfillment).gameOrderFulfillmentRefundPost(...args);
export const gameOrderFulfillmentResendPost = (...args: Parameters<InstanceType<typeof GameOrderFulfillment>['gameOrderFulfillmentResendPost']>) => getAPI(GameOrderFulfillment).gameOrderFulfillmentResendPost(...args);
export const gameOrderFulfillmentUpdatePost = (...args: Parameters<InstanceType<typeof GameOrderFulfillment>['gameOrderFulfillmentUpdatePost']>) => getAPI(GameOrderFulfillment).gameOrderFulfillmentUpdatePost(...args);
