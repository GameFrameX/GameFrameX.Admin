<template>
  <div class="sys-logDiff-container">
    <SearchForm
      v-model="state.queryParams"
      :fields="searchFields"
      authPrefix="systemLogDiff"
      @query="onQuery"
    >
      <template #buttons>
        <Button severity="danger" @click="clearLog" v-auth="'systemLogDiff:clear'">
          <i :class="faTrashCan.className" class="mr-1"></i>
          {{ t('system.log.clearLog') }}
        </Button>
      </template>
    </SearchForm>

    <Card style="margin-top: 8px">
      <template #content>
        <CrudDataTable :columns="tableColumns" :showColumnConfig="false" :value="state.logData" v-block-loading="state.loading" showGridlines stripedRows
                       style="width: 100%"
                       :totalRecords="tableParams.total"
                       :rows="tableParams.pageSize"
                       :rowsPerPageOptions="[10, 20, 50, 100]"
                       @page="onPage" showIdColumn :idColumnHeader="t('common.label.id')" idColumnWidth="180px">
          <template #body-beforeData="slotProps">
              <DiffFields :raw="slotProps.data.beforeData"/>
            </template>
          <template #body-afterData="slotProps">
              <DiffFields :raw="slotProps.data.afterData"/>
            </template>
          <template #body-snapshot="slotProps">
              <DiffFields :raw="slotProps.data.snapshot"/>
            </template>
          <template #body-action="slotProps">
              <Button link size="small" @click="openDetail(slotProps.data)">
                {{ t('system.log.logDetail') }}
              </Button>
            </template>
          <template #body-createdTime="{ data }">{{ formatUnix(data['createdTime']) }}</template>
        </CrudDataTable>
      </template>
    </Card>

    <DetailDrawer v-model="state.detailVisible" :log="state.selectedLog"/>
  </div>
</template>

<script lang="ts" setup name="systemDiffLog">
import { computed } from 'vue';
import { t } from '../../../../i18n';
import type { CrudColumnConfig } from '../../../../components/crud-data-table/types';
import { formatUnix } from '../../../../utils/formatTime';
import {faTrashCan} from '../../../../utils/icons';

import {onMounted, reactive, ref} from 'vue';
import {showConfirm, showSuccess} from '../../../../utils/message';

import {logDiffPagePost, logDiffClearPost} from '../../../../api/logDiff';
import {LogDiffFields} from '../../../../api/_shared/data-contracts';
import {usePrimeTablePage} from '../../../../composables';

import CrudDataTable from '../../../../components/crud-data-table/index.vue';
import SearchForm from '../../../../components/search-form/index.vue';
import DiffFields from './component/DiffFields.vue';
import DetailDrawer from './component/DetailDrawer.vue';

const searchFields = [
  { key: 'startTime', label: t('system.log.startTime'), type: 'date', props: { showTime: true, dateFormat: 'yy-mm-dd' } },
  { key: 'endTime', label: t('system.log.endTime'), type: 'date', props: { showTime: true, dateFormat: 'yy-mm-dd' } },
];

const state = reactive({
  loading: false,
  queryParams: {
    searchKey: undefined as string | undefined,
    startTime: undefined as string | undefined,
    endTime: undefined as string | undefined,
  },
  logData: [] as Array<LogDiffFields>,
  detailVisible: false,
  selectedLog: null as LogDiffFields | null,
});

const tableParams = ref({
  page: 1,
  pageSize: 10,
  total: 0 as any,
});

const openDetail = (row: LogDiffFields) => {
  state.selectedLog = row;
  state.detailVisible = true;
};

onMounted(async () => {
  onQuery();
});

const onQuery = async () => {
  if (state.queryParams.startTime == null) state.queryParams.startTime = undefined;
  if (state.queryParams.endTime == null) state.queryParams.endTime = undefined;

  state.loading = true;
  let params = Object.assign(state.queryParams, tableParams.value);
  var res = await logDiffPagePost(params);
  state.logData = res.data.data?.items ?? [];
  tableParams.value.total = res.data.data?.total;
  state.loading = false;
};

const clearLog = async () => {
  // 清空是不可逆的整库删除，必须二次确认（danger 样式与高危删除一致）
  const confirmed = await showConfirm(t('system.log.clearConfirm'), t('system.log.clearLog'), {type: 'danger'});
  if (!confirmed) return;
  state.loading = true;
  await logDiffClearPost();
  state.loading = false;
  showSuccess(t('system.log.clearSuccess'));
  onQuery();
};

const onPage = usePrimeTablePage(tableParams, onQuery)

const tableColumns = computed<CrudColumnConfig[]>(() => [
  { field: 'diffType', header: t('system.log.differenceTable') },
  { field: 'elapsed', header: t('system.log.elapsed'), numeric: true },
  { field: 'message', header: t('system.log.logDetail') },
  { field: 'beforeData', header: t('system.log.differenceBefore'), bodyKey: 'beforeData' },
  { field: 'afterData', header: t('system.log.differenceAfter'), bodyKey: 'afterData' },
  { field: 'snapshot', header: t('system.log.differenceField'), bodyKey: 'snapshot' },
  { field: 'action', header: t('common.table.action'), width: '80px', align: 'center', bodyKey: 'action' },
  { field: 'createdTime', header: t('common.label.createTime'), align: 'center', bodyKey: 'createdTime' },
]);
</script>
