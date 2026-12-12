export default { router: { applicationAudit: '应用审计', globalAudit: '全局审计' }, audit: {
  applicationTitle: '应用审计', globalTitle: '全局审计',
  applicationHint: '仅查看当前应用内已授权的审计事件。详情与导出同时受业务来源权限限制。',
  globalHint: '仅查看已授权的平台事件，无需选择应用。',
  selectApplication: '请先选择已授权的应用。', denied: '没有此审计范围的查看权限。',
  kind: '日志类型', operation: '操作日志', visit: '访问日志', exception: '异常日志', diff: '差异日志',
  loadFailed: '读取失败，旧数据已清除。请刷新权限后重试。', empty: '当前授权范围内没有匹配的日志。', count: '已授权范围内共 {total} 条',
  detail: '日志详情', diffType: '变更类型', before: '变更前', after: '变更后', parameters: '参数', businessData: '业务数据', result: '返回结果', message: '日志内容',
  clearConfirm: '清空当前审计入口内所有有权读取的日志？此操作无法撤销，不受当前搜索条件限制。',
} };
