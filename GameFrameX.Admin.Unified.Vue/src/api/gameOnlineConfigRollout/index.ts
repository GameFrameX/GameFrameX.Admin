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
  GameOnlineConfigRolloutPagePostData,
  GameOnlineConfigRolloutPublishPostData,
  GameOnlineConfigRolloutRollbackPostData,
  PageGameOnlineConfigRolloutRequest,
  PublishConfigRolloutRequest,
  RollbackConfigRolloutRequest,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameOnlineConfigRollout<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags gameOnlineConfigRollout
   * @name GameOnlineConfigRolloutPagePost
   * @summary 校验版本读取动作，先由有效父区服限定应用，再按版本条件筛选和分页计数。
   * @request POST:/api/gameOnlineConfigRollout/page
   */
  gameOnlineConfigRolloutPagePost = (
    data: PageGameOnlineConfigRolloutRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOnlineConfigRolloutPagePostData, any>({
      path: `/api/gameOnlineConfigRollout/page`,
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
   * @tags gameOnlineConfigRollout
   * @name GameOnlineConfigRolloutPublishPost
   * @summary 灰度发布：校验（Percent 边界 / 来源存在 / 分群已同步）→ 分配 ConfigVersion → 落版本行 → 经单一入口下发 Online → 回写确认版本并替代旧生效行。 短事务保存已授权父链及下发占位；远端结果不明保留待核对状态，禁止删除记录后盲重试。
   * @request POST:/api/gameOnlineConfigRollout/publish
   */
  gameOnlineConfigRolloutPublishPost = (
    data: PublishConfigRolloutRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOnlineConfigRolloutPublishPostData, any>({
      path: `/api/gameOnlineConfigRollout/publish`,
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
   * @tags gameOnlineConfigRollout
   * @name GameOnlineConfigRolloutRollbackPost
   * @summary 灰度回滚：版本化新下发——目标版本语义（SegmentId/Percent）恢复到新行，新行 TargetVersion 指向目标，经单一入口 rollbackConfigRollout 通道生效。 目标版本必须存在于该配置的版本序列（无论当前是否生效——恢复任一历史版本行为均合法）；成功后旧生效行置 RolledBack。
   * @request POST:/api/gameOnlineConfigRollout/rollback
   */
  gameOnlineConfigRolloutRollbackPost = (
    data: RollbackConfigRolloutRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameOnlineConfigRolloutRollbackPostData, any>({
      path: `/api/gameOnlineConfigRollout/rollback`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
}

export const gameOnlineConfigRolloutPagePost = (...args: Parameters<InstanceType<typeof GameOnlineConfigRollout>['gameOnlineConfigRolloutPagePost']>) => getAPI(GameOnlineConfigRollout).gameOnlineConfigRolloutPagePost(...args);
export const gameOnlineConfigRolloutPublishPost = (...args: Parameters<InstanceType<typeof GameOnlineConfigRollout>['gameOnlineConfigRolloutPublishPost']>) => getAPI(GameOnlineConfigRollout).gameOnlineConfigRolloutPublishPost(...args);
export const gameOnlineConfigRolloutRollbackPost = (...args: Parameters<InstanceType<typeof GameOnlineConfigRollout>['gameOnlineConfigRolloutRollbackPost']>) => getAPI(GameOnlineConfigRollout).gameOnlineConfigRolloutRollbackPost(...args);
