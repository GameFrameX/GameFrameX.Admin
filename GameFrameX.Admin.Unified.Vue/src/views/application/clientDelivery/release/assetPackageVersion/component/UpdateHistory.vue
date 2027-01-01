<template>
  <div class="gameAppAssetPackageVersionHistory-container">
    <Dialog v-model:visible="dialogVisible" modal :style="{ width: '75%' }" draggable
            :header="`${queryParams.assetPackageName} ${t('message.client.updateHistory')}`">
      <Card style="margin-top: 8px">
        <template #content>
          <CrudDataTable :columns="tableColumns" :showColumnConfig="false" :value="tableData" v-block-loading="loading" showGridlines stripedRows rowKey="id"
                         :totalRecords="tableParams.total" :rows="tableParams.pageSize"
                         :rowsPerPageOptions="[10, 20, 50, 100, 200, 500]"
                         @page="onPage">
            <template #body-createdTime="{ data }">{{ formatUnix(data['createdTime']) }}</template>
            <template #body-action="{ data }">
                <Button link @click="restoreGameAppAssetPackageVersionHistory(data)"
                        v-auth="'gameAppAssetPackageVersion:return'">
                  <i :class="faPenToSquare.className" class="mr-1"></i>{{ t('message.client.restore') }}
                </Button>
              </template>
          </CrudDataTable>
        </template>
      </Card>
      <template #footer>
        <Button @click="cancel">{{ t('message.client.close') }}</Button>
      </template>
    </Dialog>
  </div>
</template>

<script lang="ts" setup="" name="gameAppAssetPackageVersionHistory">
import { computed } from 'vue';
import { t } from '../../../../../../i18n';
import type { CrudColumnConfig } from '../../../../../../components/crud-data-table/types';
import { formatUnix } from '../../../../../../utils/formatTime';
import { faPenToSquare } from '../../../../../../utils/icons';
import {ref} from "vue";
import {showConfirm, showSuccess} from '../../../../../../utils/message';
import {auth} from '../../../../../../utils/authFunction';
import CrudDataTable from '../../../../../../components/crud-data-table/index.vue'

import { gameAppAssetPackageVersionHistoryPagePost } from '../../../../../../api/gameAppAssetPackageVersionHistory';
import { gameAppAssetPackageVersionReturnPost } from "../../../../../../api/gameAppAssetPackageVersion";
import {usePrimeTablePage} from '../../../../../../composables';

defineEmits(["reloadTable"]);
const dialogVisible = ref(false);
const loading = ref(false);
const tableData = ref<any>([]);
const queryParams = ref<any>({assetPackageName: ''});
const tableParams = ref({
  page: 1,
  pageSize: 10,
  total: 0,
});
const returnVersionPackage = ref<any>({})
// 打开弹窗
const openDialog = (row: any) => {
  queryParams.value = JSON.parse(JSON.stringify(row));
  dialogVisible.value = true;
  onQuery();
};
// 关闭弹窗
const closeDialog = () => {
  dialogVisible.value = false;
};

// 取消
const cancel = () => {
  dialogVisible.value = false;
};
// 查询操作
const onQuery = async () => {
  loading.value = true;
  let res = await gameAppAssetPackageVersionHistoryPagePost(Object.assign({versionId: queryParams.value.id}, tableParams.value));
  tableData.value = res.data.data?.items ?? [];
  tableParams.value.total = res.data.data?.total;
  loading.value = false;
};

const onPage = usePrimeTablePage(tableParams, onQuery)

// 还原
const restoreGameAppAssetPackageVersionHistory = async (row: any) => {
  const confirmed = await showConfirm(t('message.client.confirmRestore'), t('message.common.message.tip'))
  if (!confirmed) return
  let values = returnVersionPackage.value;
  values.id = row.versionId;
  values.resourceVersionHistoryId = row.id
  await gameAppAssetPackageVersionReturnPost(values);
  setTimeout(() => {
    onQuery();
  }, 1000);
  showSuccess(t('message.client.restoreSuccess'));
  closeDialog();
};



onQuery();

//将属性或者函数暴露给父组件
defineExpose({openDialog});

const tableColumns = computed<CrudColumnConfig[]>(() => [
  { field: 'createdTime', header: t('common.label.createTime'), width: '240px', bodyKey: 'createdTime' },
  { field: 'oldVersion', header: t('message.client.oldAssetVersion'), width: '160px' },
  { field: 'resourceVersion', header: t('message.client.newAssetVersion'), width: '160px' },
  ...(auth('gameAppAssetPackageVersion:return') ? [{ field: 'action', header: t('message.common.table.action'), width: '140px', align: 'center', bodyKey: 'action' } satisfies CrudColumnConfig] : []),
]);
</script>
