<template>
  <div class="sys-jobCluster-container">
    <Drawer v-model:visible="state.isVisible" :header="t('system.job.jobCluster')" :style="{ width: '40%' }">
      <CrudDataTable :columns="tableColumns" :showColumnConfig="false" :value="state.jobClusterList" v-block-loading="state.loading" showGridlines stripedRows
                 style="width: 100%; margin: 8px" :showPagination="false">
        <template #body-status="{ data }">
            <Tag v-if="data.status == 0" :value="t('system.job.blocked')"/>
            <Tag v-if="data.status == 1" :value="t('system.job.running')"/>
            <Tag v-if="data.status == 2" :value="t('system.job.paused')"/>
          </template>
        <template #body-updatedTime="{ data }">{{ formatUnix(data['updatedTime']) }}</template>
      </CrudDataTable>
    </Drawer>
  </div>
</template>

<script lang="ts" setup name="systemJobCluster">
import { computed } from 'vue';
import { t } from '../../../../../i18n';
import type { CrudColumnConfig } from '../../../../../components/crud-data-table/types';
import { formatUnix } from '../../../../../utils/formatTime';

import {onMounted, reactive} from 'vue';

import CrudDataTable from '../../../../../components/crud-data-table/index.vue';
import {systemJobJobClusterListGet} from '../../../../../api/systemJob';
import {SystemJobClusterEntity} from '../../../../../api/_shared/data-contracts';

const state = reactive({
  loading: false,
  isVisible: false,
  jobClusterList: [] as Array<SystemJobClusterEntity>,
});

onMounted(async () => {
  onQuery();
});

const onQuery = async () => {
  state.loading = true;
  var res = await systemJobJobClusterListGet();
  state.jobClusterList = res.data.data ?? [];
  state.loading = false;
};

const openDrawer = () => {
  state.isVisible = true;
};

defineExpose({openDrawer});

const tableColumns = computed<CrudColumnConfig[]>(() => [
  { field: 'clusterId', header: t('message.system.job.clusterId'), align: 'center' },
  { field: 'status', header: t('common.label.status'), align: 'center', bodyKey: 'status' },
  { field: 'description', header: t('common.label.description') },
  { field: 'updatedTime', header: t('message.common.label.updateTime'), align: 'center', bodyKey: 'updatedTime' },
]);
</script>
