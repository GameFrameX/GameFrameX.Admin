import { sessionKeyPagePost, sessionKeyAddPost, sessionKeyRotatePost, sessionKeyRenewPost, sessionKeyEnablePost, sessionKeyDisablePost } from '../../../../api/sessionKey'
import { appSignatureKeyPagePost, appSignatureKeyAddPost, appSignatureKeyRotatePost, appSignatureKeyRenewPost, appSignatureKeyEnablePost, appSignatureKeyDisablePost } from '../../../../api/appSignatureKey'

export const keyRings = {
  session: {
    permission: 'sessionKey',
    algorithm: 'AES',
    page: sessionKeyPagePost,
    add: sessionKeyAddPost,
    rotate: sessionKeyRotatePost,
    renew: sessionKeyRenewPost,
    enable: sessionKeyEnablePost,
    disable: sessionKeyDisablePost,
  },
  signature: {
    permission: 'appSignatureKey',
    algorithm: 'HMAC',
    page: appSignatureKeyPagePost,
    add: appSignatureKeyAddPost,
    rotate: appSignatureKeyRotatePost,
    renew: appSignatureKeyRenewPost,
    enable: appSignatureKeyEnablePost,
    disable: appSignatureKeyDisablePost,
  },
} as const

export type KeyKind = keyof typeof keyRings
export type KeyRow = { id: string; kid: string; isEnabled: boolean }
export type KeyReveal = { kid?: string | null; secret?: string | null }
