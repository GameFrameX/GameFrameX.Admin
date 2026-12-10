export const fieldPurposeKeys: Readonly<Record<string, string>> = {
  httpManageUrl: 'common.fieldHelp.httpAddress',
  httpManagerUrl: 'common.fieldHelp.httpAddress',
  tcpSocketUrl: 'common.fieldHelp.tcpAddress',
  webSocketUrl: 'common.fieldHelp.webSocketAddress',
  localizationKey: 'common.fieldHelp.localizationKey',
  serverParams: 'common.fieldHelp.serverParams',
  cronExpression: 'common.fieldHelp.cronExpression',
  pathTemplate: 'common.fieldHelp.pathTemplate',
  timeZone: 'common.fieldHelp.timeZone',
  md5: 'common.fieldHelp.digest',
}

const providerFieldKinds = {
  text: 'text',
  secret: 'password',
  multiline: 'textarea',
  number: 'number',
  bool: 'toggle',
  select: 'select',
} as const

export function providerFieldHelpKind(type: string) {
  return providerFieldKinds[type as keyof typeof providerFieldKinds] ?? 'text'
}
