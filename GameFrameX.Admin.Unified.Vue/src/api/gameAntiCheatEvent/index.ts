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
  AddGameAntiCheatEventRequest,
  GameAntiCheatEventDetailGetData,
  GameAntiCheatEventPagePostData,
  GameAntiCheatEventReviewPostData,
  GameAntiCheatEventSubmitPostData,
  PageGameAntiCheatEventRequest,
  UpdateGameAntiCheatEventReviewRequest,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameAntiCheatEvent<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameAntiCheatEvent
   * @name GameAntiCheatEventDetailGet
   * @summary 逐次验证详情动作；跨应用、未知归属与不存在的事件统一按不存在处理。
   * @request GET:/api/GameAntiCheatEvent/Detail
   */
  gameAntiCheatEventDetailGet = (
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
    this.http.request<GameAntiCheatEventDetailGetData, any>({
      path: `/api/GameAntiCheatEvent/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAntiCheatEvent
   * @name GameAntiCheatEventPagePost
   * @summary 逐次验证事件读取动作，在分页计数前限定当前应用与业务筛选条件。
   * @request POST:/api/GameAntiCheatEvent/Page
   */
  gameAntiCheatEventPagePost = (
    data: PageGameAntiCheatEventRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAntiCheatEventPagePostData, any>({
      path: `/api/GameAntiCheatEvent/Page`,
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
   * @tags GameAntiCheatEvent
   * @name GameAntiCheatEventReviewPost
   * @summary 人工复核动作。 <strong>合法状态迁移</strong>：仅 Pending → Approved/Rejected/Escalated；非 Pending 拒绝重审，目标状态非法拒绝。 <strong>不写处罚表</strong>：本方法只更新事件自身的复核状态与审计字段；是否据此创建处罚属 -C与 -D-followup。
   * @request POST:/api/GameAntiCheatEvent/Review
   */
  gameAntiCheatEventReviewPost = (
    data: UpdateGameAntiCheatEventReviewRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAntiCheatEventReviewPostData, any>({
      path: `/api/GameAntiCheatEvent/Review`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAntiCheatEvent
   * @name GameAntiCheatEventSubmitPost
   * @summary 反作弊事件上报接入（幂等）。 <strong>幂等策略</strong>：统一走 Foundation 协调器 + 事件表即 Store（GameFrameX.Application.GmCenter.GameAntiCheatEvent.AntiCheatEventIdempotencyStore）—— 占位即入账（本站点执行 == 持久化，无外部副作用），并发同键由 `ux_anticheat_idempotency` 唯一索引仲裁， 输家按 Replay 口径返回既有事件（不重复入账、不抛错）；ManualReviewState 固定为 Pending。 <strong>建议不自动生效</strong>：SuggestedAction 仅落字段，本方法不创建任何处罚记录； 处罚创建/撤销属 -C职责，复核通过后的映射由 -D-followup 承接。
   * @request POST:/api/GameAntiCheatEvent/Submit
   */
  gameAntiCheatEventSubmitPost = (
    data: AddGameAntiCheatEventRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAntiCheatEventSubmitPostData, any>({
      path: `/api/GameAntiCheatEvent/Submit`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
}

export const gameAntiCheatEventDetailGet = (...args: Parameters<InstanceType<typeof GameAntiCheatEvent>['gameAntiCheatEventDetailGet']>) => getAPI(GameAntiCheatEvent).gameAntiCheatEventDetailGet(...args);
export const gameAntiCheatEventPagePost = (...args: Parameters<InstanceType<typeof GameAntiCheatEvent>['gameAntiCheatEventPagePost']>) => getAPI(GameAntiCheatEvent).gameAntiCheatEventPagePost(...args);
export const gameAntiCheatEventReviewPost = (...args: Parameters<InstanceType<typeof GameAntiCheatEvent>['gameAntiCheatEventReviewPost']>) => getAPI(GameAntiCheatEvent).gameAntiCheatEventReviewPost(...args);
export const gameAntiCheatEventSubmitPost = (...args: Parameters<InstanceType<typeof GameAntiCheatEvent>['gameAntiCheatEventSubmitPost']>) => getAPI(GameAntiCheatEvent).gameAntiCheatEventSubmitPost(...args);
