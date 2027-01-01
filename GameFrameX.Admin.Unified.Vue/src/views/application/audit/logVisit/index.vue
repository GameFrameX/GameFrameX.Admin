<template>
  <div class="sys-logVisit-container">
    <SearchForm
      v-model="state.queryParams"
      :fields="searchFields"
      authPrefix="systemLogVis"
      @query="onQuery"
    >
      <template #buttons>
        <Button severity="danger" @click="clearLog" v-auth="'systemLogVis:clear'">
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
          <template #body-status="{ data }">
              <Tag v-if="data.status === '200'" severity="success" :value="t('system.log.opSuccess')"/>
              <Tag v-else severity="danger" :value="t('system.log.opFail')"/>
            </template>
          <template #body-logDateTime="{ data }">{{ formatUnix(data['logDateTime']) }}</template>
        </CrudDataTable>
      </template>
    </Card>
  </div>
</template>

<script lang="ts" setup name="systemVisLog">
import { computed } from 'vue';
import { t } from '../../../../i18n';
import type { CrudColumnConfig } from '../../../../components/crud-data-table/types';
import { formatUnix } from '../../../../utils/formatTime';
import {faTrashCan} from '../../../../utils/icons';

import {onMounted, reactive, ref} from 'vue';
import {showConfirm, showSuccess} from '../../../../utils/message';

import {logVisitPagePost, logVisitClearPost} from '../../../../api/logVisit';
import {LogVisitFields} from '../../../../api/_shared/data-contracts';
import {usePrimeTablePage} from '../../../../composables';

import CrudDataTable from '../../../../components/crud-data-table/index.vue';
import SearchForm from '../../../../components/search-form/index.vue';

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
  logData: [] as Array<LogVisitFields>,
});

const tableParams = ref({
  page: 1,
  pageSize: 10,
  total: 0 as any,
});

onMounted(async () => {
  onQuery();
});

const onQuery = async () => {
  if (state.queryParams.startTime == null) state.queryParams.startTime = undefined;
  if (state.queryParams.endTime == null) state.queryParams.endTime = undefined;

  state.loading = true;
  let params = Object.assign(state.queryParams, tableParams.value);
  var res = await logVisitPagePost(params);
  state.logData = res.data.data?.items ?? [];
  tableParams.value.total = res.data.data?.total;
  state.loading = false;
};

const clearLog = async () => {
  // 清空是不可逆的整库删除，必须二次确认（danger 样式与高危删除一致）
  const confirmed = await showConfirm(t('system.log.clearConfirm'), t('system.log.clearLog'), {type: 'danger'});
  if (!confirmed) return;
  state.loading = true;
  await logVisitClearPost();
  state.loading = false;
  showSuccess(t('system.log.clearSuccess'));
  onQuery();
};

const onPage = usePrimeTablePage(tableParams, onQuery)

const tableColumns = computed<CrudColumnConfig[]>(() => [
  { field: 'displayTitle', header: t('system.log.displayName'), width: '150px', align: 'center' },
  { field: 'actionName', header: t('system.log.methodName'), width: '150px' },
  { field: 'account', header: t('system.log.accountName'), width: '100px', align: 'center' },
  { field: 'realName', header: t('system.log.realName'), width: '100px', align: 'center' },
  { field: 'remoteIp', header: t('system.log.remoteIp'), align: 'center' },
  { field: 'location', header: t('system.log.location'), align: 'center' },
  { field: 'browser', header: t('system.log.browser'), align: 'center' },
  { field: 'os', header: t('system.log.os'), width: '120px', align: 'center' },
  { field: 'status', header: t('common.label.status'), width: '70px', align: 'center', bodyKey: 'status' },
  { field: 'elapsed', header: t('system.log.elapsed'), width: '90px', numeric: true },
  { field: 'logDateTime', header: t('system.log.logDateTime'), width: '160px', align: 'center', bodyKey: 'logDateTime' },
]);
</script>
