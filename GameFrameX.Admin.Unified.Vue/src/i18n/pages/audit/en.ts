export default { router: { applicationAudit: 'Application audit', globalAudit: 'Global audit' }, audit: {
  applicationTitle: 'Application audit', globalTitle: 'Global audit',
  applicationHint: 'Only authorized events in the selected application are shown. Details and exports also require access to the source business module.',
  globalHint: 'Only authorized platform events are shown. No application selection is required.',
  selectApplication: 'Select an authorized application first.', denied: 'You do not have permission to view this audit scope.',
  kind: 'Log type', operation: 'Operation logs', visit: 'Visit logs', exception: 'Exception logs', diff: 'Change logs',
  loadFailed: 'Loading failed. Previous data has been cleared. Refresh permissions and try again.', empty: 'No matching logs in your authorized scope.', count: '{total} records in your authorized scope',
  detail: 'Log details', diffType: 'Change type', before: 'Before', after: 'After', parameters: 'Parameters', businessData: 'Business data', result: 'Response', message: 'Log content',
  clearConfirm: 'Clear all readable logs in this audit scope? This cannot be undone. Search filters do not limit this operation.',
} };
