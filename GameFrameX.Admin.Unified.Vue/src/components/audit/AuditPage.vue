<template>
  <section class="audit-page" :aria-label="t(`audit.${scope}Title`)" :aria-busy="loading">
    <h2>{{ t(`audit.${scope}Title`) }}</h2>
    <p class="audit-hint">{{ t(`audit.${scope}Hint`) }}</p>
    <Message v-if="!canRead" severity="warn" :closable="false">{{ t(scope === 'application' && !application.selectedApplicationId ? 'audit.selectApplication' : 'audit.denied') }}</Message>
    <template v-else>
      <div class="audit-kinds" role="group" :aria-label="t('audit.kind')">
        <Button v-for="item in visibleKinds" :key="item.key" :label="t(`audit.${item.key}`)" :severity="kind === item.key ? 'primary' : 'secondary'" :aria-pressed="kind === item.key" @click="kind = item.key" />
      </div>
      <SearchForm v-model="filters" :fields="searchFields" :queryAuth="permission('page')" @query="search">
        <template #buttons>
          <Button v-if="endpoint.export && allowed('export')" :disabled="loading" severity="secondary" @click="exportRows">{{ t('system.log.exportLog') }}</Button>
          <Button v-if="allowed('clear')" :disabled="loading" severity="danger" @click="clearRows">{{ t('system.log.clearLog') }}</Button>
        </template>
      </SearchForm>
      <Message v-if="failed" severity="error" :closable="false">{{ t('audit.loadFailed') }}</Message>
      <CrudDataTable :columns="tableColumns" :showColumnConfig="false" :value="rows" :loading="loading" :totalRecords="total" :rows="pageSize" :rowsPerPageOptions="[10, 20, 50, 100]" showGridlines stripedRows showIdColumn @page="paginate">
        <template #empty>{{ t('audit.empty') }}</template>
        <template #body-logDateTime="{ data }">{{ formatUnix(data[kind === 'diff' ? 'createdTime' : 'logDateTime']) }}</template>
        <template #body-action="{ data }"><Button text :label="t('audit.detail')" @click="detail = data" /></template>
      </CrudDataTable>
      <p class="audit-count" role="status">{{ t('audit.count', { total }) }}</p>
    </template>
    <Dialog :visible="detail !== null" modal :header="t('audit.detail')" :style="{ width: 'min(1000px, calc(100vw - 32px))' }" @update:visible="detail = null">
      <dl v-if="detail" class="audit-detail">
        <template v-for="field in detailFields" :key="field.key">
          <dt>{{ field.label }}</dt><dd><pre>{{ detail[field.key] ?? '—' }}</pre></dd>
        </template>
      </dl>
    </Dialog>
  </section>
</template>

<script setup lang="ts" name="auditPage">
import type { CrudColumnConfig } from '../crud-data-table/types';
import { formatUnix } from '../../utils/formatTime';
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { useApplicationStore } from '../../stores/application';
import { useUserInfoStore } from '../../stores/userInfo';
import { t } from '../../i18n';
import SearchForm from '../search-form/index.vue';
import CrudDataTable from '../crud-data-table/index.vue';
import { downloadByData, getFileName } from '../../utils/download';
import { showConfirm, showSuccess } from '../../utils/message';
import { logOperationPagePost, logOperationExportPost, logOperationClearPost } from '../../api/logOperation';
import { logExceptionPagePost, logExceptionExportPost, logExceptionClearPost } from '../../api/logException';
import { logVisitPagePost, logVisitClearPost } from '../../api/logVisit';
import { logDiffPagePost, logDiffClearPost } from '../../api/logDiff';
import { globalLogOperationPagePost, globalLogOperationExportPost, globalLogOperationClearPost } from '../../api/globalLogOperation';
import { globalLogExceptionPagePost, globalLogExceptionExportPost, globalLogExceptionClearPost } from '../../api/globalLogException';
import { globalLogVisitPagePost, globalLogVisitClearPost } from '../../api/globalLogVisit';
import { globalLogDiffPagePost, globalLogDiffClearPost } from '../../api/globalLogDiff';
import type { LogDiffFields, LogOperationFields } from '../../api/_shared/data-contracts';

type Kind = 'operation' | 'visit' | 'exception' | 'diff';
type AuditRow = Partial<LogOperationFields & LogDiffFields>;
const props = defineProps<{ scope: 'application' | 'global' }>();
const application = useApplicationStore();
const user = useUserInfoStore();
const kinds: { key: Kind; application: string; global: string }[] = [
  { key: 'operation', application: 'systemLogOp', global: 'globalLogOperation' },
  { key: 'visit', application: 'systemLogVis', global: 'globalLogVisit' },
  { key: 'exception', application: 'systemLogEx', global: 'globalLogException' },
  { key: 'diff', application: 'systemLogDiff', global: 'globalLogDiff' },
];
const endpoints = {
  application: {
    operation: { page: logOperationPagePost, export: logOperationExportPost, clear: logOperationClearPost },
    visit: { page: logVisitPagePost, export: null, clear: logVisitClearPost },
    exception: { page: logExceptionPagePost, export: logExceptionExportPost, clear: logExceptionClearPost },
    diff: { page: logDiffPagePost, export: null, clear: logDiffClearPost },
  },
  global: {
    operation: { page: globalLogOperationPagePost, export: globalLogOperationExportPost, clear: globalLogOperationClearPost },
    visit: { page: globalLogVisitPagePost, export: null, clear: globalLogVisitClearPost },
    exception: { page: globalLogExceptionPagePost, export: globalLogExceptionExportPost, clear: globalLogExceptionClearPost },
    diff: { page: globalLogDiffPagePost, export: null, clear: globalLogDiffClearPost },
  },
};
const kind = ref<Kind>('operation');
const endpoint = computed(() => endpoints[props.scope][kind.value]);
const permissions = computed(() => user.userInfos.authBtnList ?? []);
const visibleKinds = computed(() => kinds.filter(item => permissions.value.includes(`${item[props.scope]}:page`)));
const canRead = computed(() => (props.scope === 'global' || !!application.selectedApplicationId) && visibleKinds.value.some(item => item.key === kind.value));
const permission = (action: string) => `${kinds.find(item => item.key === kind.value)![props.scope]}:${action}`;
const allowed = (action: string) => canRead.value && permissions.value.includes(permission(action));
const filters = ref<{ searchKey?: string; startTime?: string; endTime?: string }>({});
const searchFields = computed(() => [
  { key: 'startTime', label: t('system.log.startTime'), type: 'date', props: { showTime: true, dateFormat: 'yy-mm-dd' } },
  { key: 'endTime', label: t('system.log.endTime'), type: 'date', props: { showTime: true, dateFormat: 'yy-mm-dd' } },
]);
const rows = ref<AuditRow[]>([]);
const total = ref(0);
const page = ref(1);
const pageSize = ref(10);
const loading = ref(false);
const failed = ref(false);
const detail = ref<AuditRow | null>(null);
const detailFields = computed<{ key: keyof AuditRow; label: string }[]>(() => kind.value === 'diff' ? [
  { key: 'diffType', label: t('audit.diffType') },
  { key: 'beforeData', label: t('audit.before') },
  { key: 'afterData', label: t('audit.after') },
  { key: 'sql', label: 'SQL' },
  { key: 'parameters', label: t('audit.parameters') },
  { key: 'businessData', label: t('audit.businessData') },
] : [
  { key: 'displayTitle', label: t('system.log.displayName') },
  { key: 'requestUrl', label: t('system.log.requestUrl') },
  { key: 'requestParam', label: t('audit.parameters') },
  { key: 'returnResult', label: t('audit.result') },
  { key: 'message', label: t('audit.message') },
  { key: 'exception', label: t('audit.exception') },
]);
let generation = 0;
let controller: AbortController | undefined;
const invalidate = () => {
  generation++;
  controller?.abort();
  rows.value = [];
  total.value = 0;
  detail.value = null;
  loading.value = false;
};
const begin = () => {
  invalidate();
  failed.value = false;
  loading.value = true;
  controller = new AbortController();
  return { generation, signal: controller.signal };
};
const query = async () => {
  if (!canRead.value) { invalidate(); return; }
  const request = begin();
  try {
    const response = await endpoint.value.page({ ...filters.value, page: page.value, pageSize: pageSize.value }, { signal: request.signal });
    if (request.generation !== generation) return;
    rows.value = response.data.data?.items ?? [];
    total.value = response.data.data?.total ?? 0;
  } catch {
    if (request.generation === generation) failed.value = true;
  } finally {
    if (request.generation === generation) loading.value = false;
  }
};
const search = () => { page.value = 1; void query(); };
const paginate = (event: { page: number; rows: number }) => {
  page.value = event.page + 1;
  pageSize.value = event.rows;
  void query();
};
const exportRows = async () => {
  const exportApi = endpoint.value.export;
  if (!allowed('export') || !exportApi) return;
  const request = begin();
  try {
    const response = await exportApi({ ...filters.value }, { format: 'blob', signal: request.signal });
    if (request.generation !== generation || !allowed('export')) return;
    downloadByData(response.data, getFileName(response.headers));
    await query();
  } catch {
    if (request.generation === generation) failed.value = true;
  } finally {
    if (request.generation === generation) loading.value = false;
  }
};
const clearRows = async () => {
  if (!allowed('clear')) return;
  const scopeGeneration = generation;
  const confirmed = await showConfirm(t('audit.clearConfirm'), t('system.log.clearLog'), { type: 'danger' });
  if (!confirmed || scopeGeneration !== generation || !allowed('clear')) return;
  const request = begin();
  try {
    await endpoint.value.clear({ signal: request.signal });
    if (request.generation !== generation) return;
    showSuccess(t('system.log.clearSuccess'));
    await query();
  } catch {
    if (request.generation === generation) failed.value = true;
  } finally {
    if (request.generation === generation) loading.value = false;
  }
};
watch(() => [props.scope, props.scope === 'application' ? `${application.selectedApplicationId}:${application.revision}` : '', permissions.value.join('|')], () => {
  invalidate();
  filters.value = {};
  page.value = 1;
  if (!visibleKinds.value.some(item => item.key === kind.value)) kind.value = visibleKinds.value[0]?.key ?? 'operation';
  void query();
}, { immediate: true, flush: 'sync' });
watch(kind, () => { filters.value = {}; search(); });
onBeforeUnmount(invalidate);

const tableColumns = computed<CrudColumnConfig[]>(() => [
  ...(kind.value !== 'diff' ? [{ field: 'displayTitle', header: t('system.log.displayName') } satisfies CrudColumnConfig] : []),
  ...(kind.value !== 'diff' ? [{ field: 'actionName', header: t('system.log.methodName') } satisfies CrudColumnConfig] : []),
  ...(kind.value !== 'diff' ? [{ field: 'account', header: t('system.log.accountName') } satisfies CrudColumnConfig] : []),
  ...(kind.value !== 'diff' ? [{ field: 'status', header: t('common.label.status') } satisfies CrudColumnConfig] : []),
  ...(kind.value === 'diff' ? [{ field: 'diffType', header: t('audit.diffType') } satisfies CrudColumnConfig] : []),
  { field: kind.value === 'diff' ? 'createdTime' : 'logDateTime', header: t('system.log.logDateTime'), bodyKey: 'logDateTime' },
  { field: 'action', header: t('common.table.action'), bodyKey: 'action' },
]);
</script>

<style scoped>
.audit-page { padding: 16px; min-width: 0; }
.audit-page h2 { margin: 0 0 8px; font-size: 20px; }
.audit-hint { margin: 0 0 16px; color: var(--p-text-muted-color); }
.audit-kinds { display: flex; flex-wrap: wrap; gap: 8px; margin-bottom: 16px; }
.audit-count { color: var(--p-text-muted-color); font-variant-numeric: tabular-nums; }
.audit-detail { margin: 0; }
.audit-detail dt { font-weight: 600; margin-top: 16px; }
.audit-detail dd { margin: 4px 0 0; }
.audit-detail pre { margin: 0; white-space: pre-wrap; overflow-wrap: anywhere; font-size: 13px; }
</style>
