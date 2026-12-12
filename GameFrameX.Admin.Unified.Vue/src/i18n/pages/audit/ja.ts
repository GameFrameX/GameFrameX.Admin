export default { router: { applicationAudit: 'アプリ監査', globalAudit: '全体監査' }, audit: {
  applicationTitle: 'アプリ監査', globalTitle: '全体監査',
  applicationHint: '選択したアプリで許可されたイベントのみを表示します。詳細とエクスポートには業務元の権限も必要です。',
  globalHint: '許可されたプラットフォームのイベントのみを表示します。アプリの選択は不要です。',
  selectApplication: '許可されたアプリを選択してください。', denied: 'この監査範囲の閲覧権限がありません。',
  kind: 'ログ種別', operation: '操作ログ', visit: 'アクセスログ', exception: '例外ログ', diff: '変更ログ',
  loadFailed: '読み込みに失敗しました。以前のデータは消去されました。権限を更新して再試行してください。', empty: '許可された範囲に一致するログはありません。', count: '許可された範囲に {total} 件',
  detail: 'ログ詳細', diffType: '変更種別', before: '変更前', after: '変更後', parameters: 'パラメーター', businessData: '業務データ', result: '応答', message: 'ログ内容',
  clearConfirm: 'この監査範囲で閲覧可能なログをすべて消去しますか？元に戻せません。検索条件はこの操作に適用されません。',
} };
