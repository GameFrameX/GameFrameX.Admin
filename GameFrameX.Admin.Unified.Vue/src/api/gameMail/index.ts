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
  AddGameMailEntityRequest,
  GameMailAddPostData,
  GameMailDeletePostData,
  GameMailDetailGetData,
  GameMailPagePostData,
  GameMailSendPostData,
  GameMailUpdatePostData,
  PageGameMailEntityRequest,
  UpdateGameMailEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseIdRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameMail<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameMail
   * @name GameMailAddPost
   * @summary 新增
   * @request POST:/api/GameMail/Add
   */
  gameMailAddPost = (
    data: AddGameMailEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameMailAddPostData, any>({
      path: `/api/GameMail/Add`,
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
   * @tags GameMail
   * @name GameMailDeletePost
   * @summary 删除
   * @request POST:/api/GameMail/Delete
   */
  gameMailDeletePost = (data: BaseDeleteRequest, params: RequestParams = {}) =>
    this.http.request<GameMailDeletePostData, any>({
      path: `/api/GameMail/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameMail
   * @name GameMailDetailGet
   * @summary 邮件详情与列表采用一致的有效区服归属约束：跨应用、无归属或父区服损坏的历史邮件统一返回不存在， 防止通过直查详情探测其他应用或遗留数据是否存在。
   * @request GET:/api/GameMail/Detail
   */
  gameMailDetailGet = (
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
    this.http.request<GameMailDetailGetData, any>({
      path: `/api/GameMail/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameMail
   * @name GameMailPagePost
   * @summary 分页查询
   * @request POST:/api/GameMail/Page
   */
  gameMailPagePost = (
    data: PageGameMailEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameMailPagePostData, any>({
      path: `/api/GameMail/Page`,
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
   * @tags GameMail
   * @name GameMailSendPost
   * @summary 发送游戏邮件
   * @request POST:/api/GameMail/Send
   */
  gameMailSendPost = (data: BaseIdRequest, params: RequestParams = {}) =>
    this.http.request<GameMailSendPostData, any>({
      path: `/api/GameMail/Send`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameMail
   * @name GameMailUpdatePost
   * @summary 更新
   * @request POST:/api/GameMail/Update
   */
  gameMailUpdatePost = (
    data: UpdateGameMailEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameMailUpdatePostData, any>({
      path: `/api/GameMail/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameMailAddPost = (...args: Parameters<InstanceType<typeof GameMail>['gameMailAddPost']>) => getAPI(GameMail).gameMailAddPost(...args);
export const gameMailDeletePost = (...args: Parameters<InstanceType<typeof GameMail>['gameMailDeletePost']>) => getAPI(GameMail).gameMailDeletePost(...args);
export const gameMailDetailGet = (...args: Parameters<InstanceType<typeof GameMail>['gameMailDetailGet']>) => getAPI(GameMail).gameMailDetailGet(...args);
export const gameMailPagePost = (...args: Parameters<InstanceType<typeof GameMail>['gameMailPagePost']>) => getAPI(GameMail).gameMailPagePost(...args);
export const gameMailSendPost = (...args: Parameters<InstanceType<typeof GameMail>['gameMailSendPost']>) => getAPI(GameMail).gameMailSendPost(...args);
export const gameMailUpdatePost = (...args: Parameters<InstanceType<typeof GameMail>['gameMailUpdatePost']>) => getAPI(GameMail).gameMailUpdatePost(...args);
