export default { router: { applicationAudit: '애플리케이션 감사', globalAudit: '전체 감사' }, audit: {
  applicationTitle: '애플리케이션 감사', globalTitle: '전체 감사',
  applicationHint: '선택한 애플리케이션에서 허용된 이벤트만 표시합니다. 상세 정보와 내보내기에는 원본 업무 권한도 필요합니다.',
  globalHint: '허용된 플랫폼 이벤트만 표시합니다. 애플리케이션을 선택할 필요가 없습니다.',
  selectApplication: '권한이 있는 애플리케이션을 먼저 선택하세요.', denied: '이 감사 범위를 볼 권한이 없습니다.',
  kind: '로그 유형', operation: '작업 로그', visit: '접속 로그', exception: '예외 로그', diff: '변경 로그',
  loadFailed: '불러오지 못했습니다. 이전 데이터가 삭제되었습니다. 권한을 새로 고친 후 다시 시도하세요.', empty: '허용된 범위에 일치하는 로그가 없습니다.', count: '허용된 범위에 {total}개 항목',
  detail: '로그 상세', diffType: '변경 유형', before: '변경 전', after: '변경 후', parameters: '매개변수', businessData: '업무 데이터', result: '응답', message: '로그 내용',
  clearConfirm: '이 감사 범위에서 읽을 수 있는 모든 로그를 삭제할까요? 되돌릴 수 없으며 현재 검색 조건은 적용되지 않습니다.',
} };
