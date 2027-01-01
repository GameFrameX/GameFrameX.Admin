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
  AddGamePenaltyAppealEntityRequest,
  GamePenaltyAppealAddPostData,
  GamePenaltyAppealDeletePostData,
  GamePenaltyAppealDetailGetData,
  GamePenaltyAppealPagePostData,
  GamePenaltyAppealReviewPostData,
  GamePenaltyAppealUpdatePostData,
  PageGamePenaltyAppealEntityRequest,
  ReviewGamePenaltyAppealEntityRequest,
  UpdateGamePenaltyAppealEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GamePenaltyAppeal<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GamePenaltyAppeal
   * @name GamePenaltyAppealAddPost
   * @summary 提交申诉：在已授权应用的处罚父链快照确认内校验生效状态和待审重复（并发新增同一处罚的申诉在提交时冲突重试，重试后复查到重复即拒绝）；Status 服务端强制为 Pending。
   * @request POST:/api/GamePenaltyAppeal/Add
   */
  gamePenaltyAppealAddPost = (
    data: AddGamePenaltyAppealEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePenaltyAppealAddPostData, any>({
      path: `/api/GamePenaltyAppeal/Add`,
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
   * @tags GamePenaltyAppeal
   * @name GamePenaltyAppealDeletePost
   * @summary 删除
   * @request POST:/api/GamePenaltyAppeal/Delete
   */
  gamePenaltyAppealDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePenaltyAppealDeletePostData, any>({
      path: `/api/GamePenaltyAppeal/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePenaltyAppeal
   * @name GamePenaltyAppealDetailGet
   * @summary 详情
   * @request GET:/api/GamePenaltyAppeal/Detail
   */
  gamePenaltyAppealDetailGet = (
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
    this.http.request<GamePenaltyAppealDetailGetData, any>({
      path: `/api/GamePenaltyAppeal/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePenaltyAppeal
   * @name GamePenaltyAppealPagePost
   * @summary 分页查询
   * @request POST:/api/GamePenaltyAppeal/Page
   */
  gamePenaltyAppealPagePost = (
    data: PageGamePenaltyAppealEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePenaltyAppealPagePostData, any>({
      path: `/api/GamePenaltyAppeal/Page`,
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
   * @tags GamePenaltyAppeal
   * @name GamePenaltyAppealReviewPost
   * @summary 同事务读取原申诉与已授权应用的处罚父链，以版本条件确认未被并发修改后审核；仅 Pending 可审核。通过时同步撤销关联处罚并写 SourceAppealId，驳回时写 Rejected；审核人和时间取服务端。
   * @request POST:/api/GamePenaltyAppeal/Review
   */
  gamePenaltyAppealReviewPost = (
    data: ReviewGamePenaltyAppealEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePenaltyAppealReviewPostData, any>({
      path: `/api/GamePenaltyAppeal/Review`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePenaltyAppeal
   * @name GamePenaltyAppealUpdatePost
   * @summary 更新
   * @request POST:/api/GamePenaltyAppeal/Update
   */
  gamePenaltyAppealUpdatePost = (
    data: UpdateGamePenaltyAppealEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePenaltyAppealUpdatePostData, any>({
      path: `/api/GamePenaltyAppeal/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gamePenaltyAppealAddPost = (...args: Parameters<InstanceType<typeof GamePenaltyAppeal>['gamePenaltyAppealAddPost']>) => getAPI(GamePenaltyAppeal).gamePenaltyAppealAddPost(...args);
export const gamePenaltyAppealDeletePost = (...args: Parameters<InstanceType<typeof GamePenaltyAppeal>['gamePenaltyAppealDeletePost']>) => getAPI(GamePenaltyAppeal).gamePenaltyAppealDeletePost(...args);
export const gamePenaltyAppealDetailGet = (...args: Parameters<InstanceType<typeof GamePenaltyAppeal>['gamePenaltyAppealDetailGet']>) => getAPI(GamePenaltyAppeal).gamePenaltyAppealDetailGet(...args);
export const gamePenaltyAppealPagePost = (...args: Parameters<InstanceType<typeof GamePenaltyAppeal>['gamePenaltyAppealPagePost']>) => getAPI(GamePenaltyAppeal).gamePenaltyAppealPagePost(...args);
export const gamePenaltyAppealReviewPost = (...args: Parameters<InstanceType<typeof GamePenaltyAppeal>['gamePenaltyAppealReviewPost']>) => getAPI(GamePenaltyAppeal).gamePenaltyAppealReviewPost(...args);
export const gamePenaltyAppealUpdatePost = (...args: Parameters<InstanceType<typeof GamePenaltyAppeal>['gamePenaltyAppealUpdatePost']>) => getAPI(GamePenaltyAppeal).gamePenaltyAppealUpdatePost(...args);
