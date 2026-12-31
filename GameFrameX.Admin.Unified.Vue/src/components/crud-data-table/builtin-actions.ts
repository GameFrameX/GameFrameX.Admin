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
