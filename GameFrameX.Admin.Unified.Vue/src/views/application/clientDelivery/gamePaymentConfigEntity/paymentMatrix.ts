export type PackageScope = {id: string; packageName: string; parentPackageId?: string; platformInheritanceMode: number}
export type Slot = {packageId: string; payChannel: string; isSandbox: boolean; isEnabled: boolean}
export type PaymentState = 'configured' | 'inherited' | 'disabled' | 'missing' | 'conflict' | 'parentDisabled'

/** 同一次应用查询的分包与配置仅用于展示，支付决策由服务端完成。 */
export function createPaymentMatrix(packages: PackageScope[], slots: Slot[]) {
  const byId = new Map(packages.map(p => [String(p.id), p]))
  const own = new Set(slots.map(s => String(s.packageId)))
  const byKey = new Map(slots.map(s => [`${s.packageId}/${s.payChannel}/${s.isSandbox}`, s]))
  return (source: PackageScope, channel: string, sandbox: boolean): PaymentState => {
    if (source.platformInheritanceMode === 3) return 'disabled'
    const inherited = source.platformInheritanceMode === 1
    const target = inherited ? byId.get(String(source.parentPackageId)) : source
    if (inherited && own.has(String(source.id))) return 'conflict'
    if (!target || target.platformInheritanceMode === 3) return 'parentDisabled'
    if (target.platformInheritanceMode !== 2 || (inherited && target.parentPackageId)) return 'conflict'
    const slot = byKey.get(`${target.id}/${channel}/${sandbox}`)
    if (!slot) return 'missing'
    if (!slot.isEnabled) return 'disabled'
    return inherited ? 'inherited' : 'configured'
  }
}
