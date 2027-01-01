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
  GameHomeGetOnlinePostData,
  GameHomeOnlineTrendPostData,
  GameHomeOverviewPostData,
} from "./types";
import { HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameHome<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameHome
   * @name GameHomeGetOnlinePost
   * @summary 获取在线玩家信息
   * @request POST:/api/GameHome/GetOnline
   */
  gameHomeGetOnlinePost = (params: RequestParams = {}) =>
    this.http.request<GameHomeGetOnlinePostData, any>({
      path: `/api/GameHome/GetOnline`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameHome
   * @name GameHomeOnlineTrendPost
   * @summary 首页 24h 在线人数时序：最近 24 个整点桶回读采样表，桶内取最后一次采样，缺桶为 null
   * @request POST:/api/GameHome/OnlineTrend
   */
  gameHomeOnlineTrendPost = (params: RequestParams = {}) =>
    this.http.request<GameHomeOnlineTrendPostData, any>({
      path: `/api/GameHome/OnlineTrend`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameHome
   * @name GameHomeOverviewPost
   * @summary 首页运营驾驶舱仅读取当前应用，各订单、玩家与区服卡片分别检查来源模块读取权限。
   * @request POST:/api/GameHome/Overview
   */
  gameHomeOverviewPost = (params: RequestParams = {}) =>
    this.http.request<GameHomeOverviewPostData, any>({
      path: `/api/GameHome/Overview`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
}

export const gameHomeGetOnlinePost = (...args: Parameters<InstanceType<typeof GameHome>['gameHomeGetOnlinePost']>) => getAPI(GameHome).gameHomeGetOnlinePost(...args);
export const gameHomeOnlineTrendPost = (...args: Parameters<InstanceType<typeof GameHome>['gameHomeOnlineTrendPost']>) => getAPI(GameHome).gameHomeOnlineTrendPost(...args);
export const gameHomeOverviewPost = (...args: Parameters<InstanceType<typeof GameHome>['gameHomeOverviewPost']>) => getAPI(GameHome).gameHomeOverviewPost(...args);
