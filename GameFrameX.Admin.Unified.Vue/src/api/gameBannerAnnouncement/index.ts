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
  AddGameBannerAnnouncementEntityRequest,
  GameBannerAnnouncementAddPostData,
  GameBannerAnnouncementDeletePostData,
  GameBannerAnnouncementDetailGetData,
  GameBannerAnnouncementPagePostData,
  GameBannerAnnouncementUpdatePostData,
  PageGameBannerAnnouncementEntityRequest,
  UpdateGameBannerAnnouncementEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameBannerAnnouncement<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameBannerAnnouncement
   * @name GameBannerAnnouncementAddPost
   * @summary 新增
   * @request POST:/api/GameBannerAnnouncement/Add
   */
  gameBannerAnnouncementAddPost = (
    data: AddGameBannerAnnouncementEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameBannerAnnouncementAddPostData, any>({
      path: `/api/GameBannerAnnouncement/Add`,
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
   * @tags GameBannerAnnouncement
   * @name GameBannerAnnouncementDeletePost
   * @summary 删除
   * @request POST:/api/GameBannerAnnouncement/Delete
   */
  gameBannerAnnouncementDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameBannerAnnouncementDeletePostData, any>({
      path: `/api/GameBannerAnnouncement/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameBannerAnnouncement
   * @name GameBannerAnnouncementDetailGet
   * @summary 详情
   * @request GET:/api/GameBannerAnnouncement/Detail
   */
  gameBannerAnnouncementDetailGet = (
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
    this.http.request<GameBannerAnnouncementDetailGetData, any>({
      path: `/api/GameBannerAnnouncement/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameBannerAnnouncement
   * @name GameBannerAnnouncementPagePost
   * @summary 分页查询
   * @request POST:/api/GameBannerAnnouncement/Page
   */
  gameBannerAnnouncementPagePost = (
    data: PageGameBannerAnnouncementEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameBannerAnnouncementPagePostData, any>({
      path: `/api/GameBannerAnnouncement/Page`,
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
   * @tags GameBannerAnnouncement
   * @name GameBannerAnnouncementUpdatePost
   * @summary 更新
   * @request POST:/api/GameBannerAnnouncement/Update
   */
  gameBannerAnnouncementUpdatePost = (
    data: UpdateGameBannerAnnouncementEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameBannerAnnouncementUpdatePostData, any>({
      path: `/api/GameBannerAnnouncement/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameBannerAnnouncementAddPost = (...args: Parameters<InstanceType<typeof GameBannerAnnouncement>['gameBannerAnnouncementAddPost']>) => getAPI(GameBannerAnnouncement).gameBannerAnnouncementAddPost(...args);
export const gameBannerAnnouncementDeletePost = (...args: Parameters<InstanceType<typeof GameBannerAnnouncement>['gameBannerAnnouncementDeletePost']>) => getAPI(GameBannerAnnouncement).gameBannerAnnouncementDeletePost(...args);
export const gameBannerAnnouncementDetailGet = (...args: Parameters<InstanceType<typeof GameBannerAnnouncement>['gameBannerAnnouncementDetailGet']>) => getAPI(GameBannerAnnouncement).gameBannerAnnouncementDetailGet(...args);
export const gameBannerAnnouncementPagePost = (...args: Parameters<InstanceType<typeof GameBannerAnnouncement>['gameBannerAnnouncementPagePost']>) => getAPI(GameBannerAnnouncement).gameBannerAnnouncementPagePost(...args);
export const gameBannerAnnouncementUpdatePost = (...args: Parameters<InstanceType<typeof GameBannerAnnouncement>['gameBannerAnnouncementUpdatePost']>) => getAPI(GameBannerAnnouncement).gameBannerAnnouncementUpdatePost(...args);
