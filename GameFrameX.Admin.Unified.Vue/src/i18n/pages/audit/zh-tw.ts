export default { router: { applicationAudit: '應用稽核', globalAudit: '全域稽核' }, audit: {
  applicationTitle: '應用稽核', globalTitle: '全域稽核',
  applicationHint: '僅查看目前應用內已授權的稽核事件。詳情與匯出同時受業務來源權限限制。',
  globalHint: '僅查看已授權的平台事件，無需選擇應用。',
  selectApplication: '請先選擇已授權的應用。', denied: '沒有此稽核範圍的查看權限。',
  kind: '日誌類型', operation: '操作日誌', visit: '存取日誌', exception: '異常日誌', diff: '差異日誌',
  loadFailed: '讀取失敗，舊資料已清除。請重新整理權限後重試。', empty: '目前授權範圍內沒有符合的日誌。', count: '已授權範圍內共 {total} 筆',
  detail: '日誌詳情', diffType: '變更類型', before: '變更前', after: '變更後', parameters: '參數', businessData: '業務資料', result: '回傳結果', message: '日誌內容',
  clearConfirm: '清空目前稽核入口內所有有權讀取的日誌？此操作無法復原，不受目前搜尋條件限制。',
} };
