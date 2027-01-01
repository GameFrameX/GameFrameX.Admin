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
  DeleteFileRequest,
  FileDeletePostData,
  FileDownloadFilePostData,
  FileExportDownloadGetData,
  FilePagePostData,
  FilePlatformDownloadPostData,
  FilePlatformPagePostData,
  FilePlatformUploadFileFromBase64PostData,
  FilePlatformUploadFilePostData,
  FilePlatformUploadFilePostPayload,
  FilePlatformUploadFilesPostData,
  FilePlatformUploadFilesPostPayload,
  FileRequest,
  FileSelfSignatureGetData,
  FileUpdatePostData,
  FileUploadAvatarPostData,
  FileUploadAvatarPostPayload,
  FileUploadFileFromBase64PostData,
  FileUploadFilePostData,
  FileUploadFilePostPayload,
  FileUploadFilesPostData,
  FileUploadFilesPostPayload,
  FileUploadSignaturePostData,
  FileUploadSignaturePostPayload,
  PageFileRequest,
  UploadFileFromBase64Request,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class File<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags file
   * @name FileDeletePost
   * @summary 删除文件
   * @request POST:/api/file/delete
   */
  fileDeletePost = (data: DeleteFileRequest, params: RequestParams = {}) =>
    this.http.request<FileDeletePostData, any>({
      path: `/api/file/delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags file
   * @name FileDownloadFilePost
   * @summary 根据文件Id或Url下载
   * @request POST:/api/file/downloadFile
   */
  fileDownloadFilePost = (data: FileRequest, params: RequestParams = {}) =>
    this.http.request<FileDownloadFilePostData, any>({
      path: `/api/file/downloadFile`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags file
   * @name FileExportDownloadGet
   * @summary 受控导出文件下载：每次重取均实时校验账号状态、目标应用成员身份、文件应用归属及来源模块读权与导出权。 适用于新生成导出文件及已迁移带明确应用归属的旧导出文件；缺少归属元数据（`FileScope!=Application`、 `ApplicationId` 为空或跨应用、`SourceModule` 缺失或非业务导出源）的历史文件一律按不存在拒绝，禁止 fallback 放行。 仅撤销导出权限时返回 403 且不影响发货等其他动作；撤销应用授权返回 404；账号失效返回 401。
   * @request GET:/api/file/exportDownload
   */
  fileExportDownloadGet = (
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
    this.http.request<FileExportDownloadGetData, any>({
      path: `/api/file/exportDownload`,
      method: "GET",
      query: query,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags file
   * @name FilePagePost
   * @summary 先按应用、文件名和时间窗缩小候选，复核审计工作簿的主体与来源权限后再统计并分页。
   * @request POST:/api/file/page
   */
  filePagePost = (data: PageFileRequest, params: RequestParams = {}) =>
    this.http.request<FilePagePostData, any>({
      path: `/api/file/page`,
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
   * @tags file
   * @name FilePlatformDownloadPost
   * @summary 平台下载再次限定平台归属，不能凭全局文件权限下载应用文件。
   * @request POST:/api/file/platformDownload
   */
  filePlatformDownloadPost = (data: FileRequest, params: RequestParams = {}) =>
    this.http.request<FilePlatformDownloadPostData, any>({
      path: `/api/file/platformDownload`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags file
   * @name FilePlatformPagePost
   * @summary 平台文件入口只展示明确 Platform 且来源为文件模块的记录，未知与个人文件均不参与。
   * @request POST:/api/file/platformPage
   */
  filePlatformPagePost = (data: PageFileRequest, params: RequestParams = {}) =>
    this.http.request<FilePlatformPagePostData, any>({
      path: `/api/file/platformPage`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags file
   * @name FilePlatformUploadFilePost
   * @summary 上传平台自用文件。
   * @request POST:/api/file/platformUploadFile
   */
  filePlatformUploadFilePost = (
    data: FilePlatformUploadFilePostPayload,
    params: RequestParams = {},
  ) =>
    this.http.request<FilePlatformUploadFilePostData, any>({
      path: `/api/file/platformUploadFile`,
      method: "POST",
      body: data,
      type: ContentType.FormData,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags file
   * @name FilePlatformUploadFileFromBase64Post
   * @summary 从 Base64 上传平台自用文件。
   * @request POST:/api/file/platformUploadFileFromBase64
   */
  filePlatformUploadFileFromBase64Post = (
    data: UploadFileFromBase64Request,
    params: RequestParams = {},
  ) =>
    this.http.request<FilePlatformUploadFileFromBase64PostData, any>({
      path: `/api/file/platformUploadFileFromBase64`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags file
   * @name FilePlatformUploadFilesPost
   * @summary 批量上传平台自用文件。
   * @request POST:/api/file/platformUploadFiles
   */
  filePlatformUploadFilesPost = (
    data: FilePlatformUploadFilesPostPayload,
    params: RequestParams = {},
  ) =>
    this.http.request<FilePlatformUploadFilesPostData, any>({
      path: `/api/file/platformUploadFiles`,
      method: "POST",
      body: data,
      type: ContentType.FormData,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags file
   * @name FileSelfSignatureGet
   * @summary 仅返回有效当前账号所引用且由本人持有的未删除签名；对象存储内容经服务端读流，不重定向到公共地址。
   * @request GET:/api/file/selfSignature
   */
  fileSelfSignatureGet = (params: RequestParams = {}) =>
    this.http.request<FileSelfSignatureGetData, any>({
      path: `/api/file/selfSignature`,
      method: "GET",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags file
   * @name FileUpdatePost
   * @summary 更新文件
   * @request POST:/api/file/update
   */
  fileUpdatePost = (data: FileRequest, params: RequestParams = {}) =>
    this.http.request<FileUpdatePostData, any>({
      path: `/api/file/update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags file
   * @name FileUploadAvatarPost
   * @summary 上传头像
   * @request POST:/api/file/uploadAvatar
   */
  fileUploadAvatarPost = (
    data: FileUploadAvatarPostPayload,
    params: RequestParams = {},
  ) =>
    this.http.request<FileUploadAvatarPostData, any>({
      path: `/api/file/uploadAvatar`,
      method: "POST",
      body: data,
      type: ContentType.FormData,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * @description 可选查询参数 fileScope 默认为 Application。选择 Platform 时单独验证平台权限。
   *
   * @tags file
   * @name FileUploadFilePost
   * @summary 上传当前应用文件；平台自用文件必须显式选择范围并通过平台权限校验。
   * @request POST:/api/file/uploadFile
   */
  fileUploadFilePost = (
    data: FileUploadFilePostPayload,
    query?: {
      /** 可选的存储路径。 */
      path?: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<FileUploadFilePostData, any>({
      path: `/api/file/uploadFile`,
      method: "POST",
      query: query,
      body: data,
      type: ContentType.FormData,
      format: "json",
      ...params,
      applicationHeader: "optional",
    });
  /**
   * @description 可通过查询参数 fileScope 显式选择 Platform，默认使用当前应用。
   *
   * @tags file
   * @name FileUploadFileFromBase64Post
   * @summary 从 Base64 上传文件，沿用与表单上传相同的范围、授权和去重边界。
   * @request POST:/api/file/uploadFileFromBase64
   */
  fileUploadFileFromBase64Post = (
    data: UploadFileFromBase64Request,
    params: RequestParams = {},
  ) =>
    this.http.request<FileUploadFileFromBase64PostData, any>({
      path: `/api/file/uploadFileFromBase64`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "optional",
    });
  /**
   * @description 批次内每个文件使用相同的 fileScope 查询参数。
   *
   * @tags file
   * @name FileUploadFilesPost
   * @summary 批量上传同一范围的文件，所有新记录显式保留当前授权应用或平台归属。
   * @request POST:/api/file/uploadFiles
   */
  fileUploadFilesPost = (
    data: FileUploadFilesPostPayload,
    params: RequestParams = {},
  ) =>
    this.http.request<FileUploadFilesPostData, any>({
      path: `/api/file/uploadFiles`,
      method: "POST",
      body: data,
      type: ContentType.FormData,
      format: "json",
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags file
   * @name FileUploadSignaturePost
   * @summary 上传电子签名
   * @request POST:/api/file/uploadSignature
   */
  fileUploadSignaturePost = (
    data: FileUploadSignaturePostPayload,
    params: RequestParams = {},
  ) =>
    this.http.request<FileUploadSignaturePostData, any>({
      path: `/api/file/uploadSignature`,
      method: "POST",
      body: data,
      type: ContentType.FormData,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
}

export const fileDeletePost = (...args: Parameters<InstanceType<typeof File>['fileDeletePost']>) => getAPI(File).fileDeletePost(...args);
export const fileDownloadFilePost = (...args: Parameters<InstanceType<typeof File>['fileDownloadFilePost']>) => getAPI(File).fileDownloadFilePost(...args);
export const fileExportDownloadGet = (...args: Parameters<InstanceType<typeof File>['fileExportDownloadGet']>) => getAPI(File).fileExportDownloadGet(...args);
export const filePagePost = (...args: Parameters<InstanceType<typeof File>['filePagePost']>) => getAPI(File).filePagePost(...args);
export const filePlatformDownloadPost = (...args: Parameters<InstanceType<typeof File>['filePlatformDownloadPost']>) => getAPI(File).filePlatformDownloadPost(...args);
export const filePlatformPagePost = (...args: Parameters<InstanceType<typeof File>['filePlatformPagePost']>) => getAPI(File).filePlatformPagePost(...args);
export const filePlatformUploadFilePost = (...args: Parameters<InstanceType<typeof File>['filePlatformUploadFilePost']>) => getAPI(File).filePlatformUploadFilePost(...args);
export const filePlatformUploadFileFromBase64Post = (...args: Parameters<InstanceType<typeof File>['filePlatformUploadFileFromBase64Post']>) => getAPI(File).filePlatformUploadFileFromBase64Post(...args);
export const filePlatformUploadFilesPost = (...args: Parameters<InstanceType<typeof File>['filePlatformUploadFilesPost']>) => getAPI(File).filePlatformUploadFilesPost(...args);
export const fileSelfSignatureGet = (...args: Parameters<InstanceType<typeof File>['fileSelfSignatureGet']>) => getAPI(File).fileSelfSignatureGet(...args);
export const fileUpdatePost = (...args: Parameters<InstanceType<typeof File>['fileUpdatePost']>) => getAPI(File).fileUpdatePost(...args);
export const fileUploadAvatarPost = (...args: Parameters<InstanceType<typeof File>['fileUploadAvatarPost']>) => getAPI(File).fileUploadAvatarPost(...args);
export const fileUploadFilePost = (...args: Parameters<InstanceType<typeof File>['fileUploadFilePost']>) => getAPI(File).fileUploadFilePost(...args);
export const fileUploadFileFromBase64Post = (...args: Parameters<InstanceType<typeof File>['fileUploadFileFromBase64Post']>) => getAPI(File).fileUploadFileFromBase64Post(...args);
export const fileUploadFilesPost = (...args: Parameters<InstanceType<typeof File>['fileUploadFilesPost']>) => getAPI(File).fileUploadFilesPost(...args);
export const fileUploadSignaturePost = (...args: Parameters<InstanceType<typeof File>['fileUploadSignaturePost']>) => getAPI(File).fileUploadSignaturePost(...args);
