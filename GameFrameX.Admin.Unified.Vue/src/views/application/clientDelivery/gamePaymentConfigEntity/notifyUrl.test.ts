import { test, expect } from 'vitest'
import {
  NOTIFY_ACTION_MAP,
  buildNotifyAction,
  buildNotifyUrl,
  capitalizeChannel,
} from './notifyUrl'

test('NOTIFY_ACTION_MAP maps known channels to lowerCamelCase actions', () => {
  expect(NOTIFY_ACTION_MAP.apple).toBe('notifyApple')
  expect(NOTIFY_ACTION_MAP.google).toBe('notifyGoogle')
  expect(NOTIFY_ACTION_MAP.alipay).toBe('notifyAliPay')
  expect(NOTIFY_ACTION_MAP.xsolla).toBe('notifyXsolla')
})

test('buildNotifyAction returns mapped action for known channels', () => {
  expect(buildNotifyAction('apple')).toBe('notifyApple')
  expect(buildNotifyAction('google')).toBe('notifyGoogle')
  expect(buildNotifyAction('alipay')).toBe('notifyAliPay')
  expect(buildNotifyAction('xsolla')).toBe('notifyXsolla')
})

test('buildNotifyAction falls back to notify${capitalize(channel)} for unknown channels without breaking known map', () => {
  expect(buildNotifyAction('wechat')).toBe('notifyWeChatPay')
  expect(buildNotifyAction('stripe')).toBe('notifyStripe')
  // 已知渠道不受 fallback 影响（回归保护）
  expect(buildNotifyAction('apple')).toBe('notifyApple')
  expect(buildNotifyAction('ALIPAY')).toBe('notifyALIPAY') // fallback 保留 remainder 原样，仅首字母大写
})

test('capitalizeChannel handles empty / single-char / multi-char', () => {
  expect(capitalizeChannel('')).toBe('')
  expect(capitalizeChannel('a')).toBe('A')
  expect(capitalizeChannel('wechat')).toBe('Wechat')
})

test('所有已知渠道必须携带可信应用和来源分包，保留大整数精度', () => {
  const expected = {
    wechat: 'notifyWeChatPay', wechatminigame: 'notifyGoodsDelivery',
    apple: 'notifyApple', google: 'notifyGoogle', alipay: 'notifyAliPay', xsolla: 'notifyXsolla',
  }
  expect(NOTIFY_ACTION_MAP).toEqual(expected)
  for (const [payChannel, action] of Object.entries(expected)) {
    const url = buildNotifyUrl({applicationId: '9007199254740993', packageId: 42, payChannel})
    expect(url).toBe(`/9007199254740993/42/${action}`)
    expect(url).not.toMatch(/[?#]|\/Notify|\/gamePlayerOrder\//)
    expect(buildNotifyUrl({applicationId: 1, packageId: 42, payChannel: payChannel.toUpperCase()})).toBe(`/1/42/${action}`)
  }
})

test('缺少合法路径段时不生成地址', () => {
  for (const id of [undefined, '', 0, -1, '4/5', '9223372036854775808', Number.MAX_SAFE_INTEGER + 1]) {
    expect(() => buildNotifyUrl({applicationId: 1, packageId: id, payChannel: 'apple'})).toThrow()
    expect(() => buildNotifyUrl({applicationId: id, packageId: 1, payChannel: 'apple'})).toThrow()
  }
  expect(() => buildNotifyUrl({applicationId: 1, packageId: 2, payChannel: 'bad'})).toThrow()
})
