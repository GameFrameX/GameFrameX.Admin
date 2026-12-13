import { File as FileApi } from './index'
import { getAPI } from '../../utils/axiosUtils'
import { ContentType } from '../_shared/http-client'
import type { FileUploadFilePostPayload, FileUploadFilesPostPayload, UploadFileFromBase64Request } from './types'

export const platformUploadFile = (body: FileUploadFilePostPayload) => getAPI(FileApi).http.request({
  path: '/api/file/platformUploadFile', method: 'POST', type: ContentType.FormData, body,
})

export const platformUploadFiles = (body: FileUploadFilesPostPayload) => getAPI(FileApi).http.request({
  path: '/api/file/platformUploadFiles', method: 'POST', type: ContentType.FormData, body,
})

export const platformUploadFileFromBase64 = (body: UploadFileFromBase64Request) => getAPI(FileApi).http.request({
  path: '/api/file/platformUploadFileFromBase64', method: 'POST', type: ContentType.Json, body,
})
