/** 已知支付渠道 → 后端 GamePlayerOrderController 公开回调 action 的 lowerCamelCase URL 段。 */
export const NOTIFY_ACTION_MAP: Record<string, string> = {
  wechat: 'notifyWeChatPay',
  wechatminigame: 'notifyGoodsDelivery',
  apple: 'notifyApple',
  google: 'notifyGoogle',
  xsolla: 'notifyXsolla',
  alipay: 'notifyAliPay',
};

/**
 * 把渠道标识首字母大写（lower-case remainder 保留原样），用于未知渠道 fallback。
 * 空字符串返回空串，调用方负责兜底。
 */
export const capitalizeChannel = (channel: string): string => {
  if (!channel) return '';
  return channel.charAt(0).toUpperCase() + channel.slice(1);
};

/**
 * 解析渠道对应的 Notify action URL 段。已知渠道走映射；未知渠道 fallback `notify${capitalize(channel)}`，
 * 不破坏已知渠道映射。
 */
export const buildNotifyAction = (channel: string): string => {
  const known = NOTIFY_ACTION_MAP[channel];
  if (known) return known;
  return `notify${capitalizeChannel(channel)}`;
};

/** 复制回调地址行数据的最小契约（与列表行字段对齐，宽松可选）。 */
export interface NotifyUrlRow {
  payChannel?: string;
  applicationId?: number | string;
  packageId?: number | string;
}

function requireId(value: string | number | undefined): string {
  if ((typeof value === 'number' && !Number.isSafeInteger(value)) || !/^[1-9]\d*$/.test(String(value)) || BigInt(String(value)) > 9223372036854775807n) {
    throw new Error('无效的应用或分包编号')
  }
  return String(value)
}

export const buildNotifyUrl = (row: NotifyUrlRow): string => {
  const channel = row.payChannel?.toLowerCase() ?? ''
  if (!Object.hasOwn(NOTIFY_ACTION_MAP, channel)) throw new Error('不支持的支付渠道')
  return `/${requireId(row.applicationId)}/${requireId(row.packageId)}/${buildNotifyAction(channel)}`
}
