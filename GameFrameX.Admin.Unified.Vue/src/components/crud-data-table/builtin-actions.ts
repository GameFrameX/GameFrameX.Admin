import type { CrudAction } from './types'


/** 创建自定义操作按钮 */
export function createAction(
  auth: string,
  onClick: (row: any) => void,
  options?: {
    label?: string
    icon?: string
    severity?: CrudAction['severity']
    visible?: (row: any) => boolean
  },
): CrudAction {
  return {
    auth,
    label: options?.label ?? auth,
    icon: options?.icon,
    severity: options?.severity,
    visible: options?.visible,
    onClick,
  }
}

/** 兼容已有的双参数调用，行级可见性由表格统一判断。 */
export function withVisible(fn: (row: any) => void, visible: (row: any) => boolean): (row: any) => void
export function withVisible(fn: (row: any) => void): (row: any) => void {
  // visible 检查移到组件层面，这里仅透传
  return fn
}
