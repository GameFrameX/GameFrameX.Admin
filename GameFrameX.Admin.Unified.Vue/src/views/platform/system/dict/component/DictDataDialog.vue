<template>
  <div class="sys-dictData-container">
    <Dialog v-model:visible="state.dialogVisible" draggable modal :style="{ width: 'min(980px, calc(100vw - 32px))' }"
            :header="t('system.dict.dictValueList')">
      <Card style="margin-bottom: 8px">
        <template #content>
          <form @submit.prevent class="flex flex-wrap gap-2 align-items-end">
            <div class="field">
              <label>{{ t('system.dict.dictValue') }}</label>
              <InputText v-model="state.queryParams.value" :placeholder="t('system.dict.dictValue')" class="w-full"/>
            </div>
            <div class="field">
              <label>{{ t('common.label.code') }}</label>
              <InputText v-model="state.queryParams.code" :placeholder="t('common.label.code')" class="w-full"/>
            </div>
            <div class="flex gap-2">
              <Button @click="onQuery">
                <i class="fa-solid fa-magnifying-glass mr-1"></i>
                {{ t('common.button.search') }}
              </Button>
              <Button severity="secondary" @click="resetQuery">
                <i class="fa-solid fa-arrows-rotate mr-1"></i>
                {{ t('common.button.reset') }}
              </Button>
            </div>
            <Button @click="openAddDictData">
              <i class="fa-solid fa-plus mr-1"></i>
              {{ t('common.button.add') }}
            </Button>
          </form>
        </template>
      </Card>

      <CrudDataTable :columns="tableColumns" :showColumnConfig="false" :value="state.dictDataData" v-block-loading="state.loading" showGridlines stripedRows
                     style="width: 100%"
                     :totalRecords="tableParams.total"
                     :rows="tableParams.pageSize"
                     :rowsPerPageOptions="[10, 20, 50, 100]"
                     @page="onPage">
        <template #body-value="{ data }">
            <Tag :severity="tagSeverityMap[data.tagType]" :style="data.styleSetting" :class="data.classSetting">
              {{ data.value }}
            </Tag>
          </template>
        <template #body-isEnabled="{ data }">
            <Tag v-if="isEnabled(data)" severity="success" :value="t('common.label.enable')"/>
            <Tag v-else severity="danger" :value="t('common.label.disable')"/>
          </template>
        <template #body-createdTime="{ data }">{{ formatUnix(data['createdTime']) }}</template>
        <template #body-extData="{ data }">
            <Tag v-if="data.extData == null || data.extData == ''" severity="warn"
                 :value="t('system.dict.extDataEmpty')"/>
            <Tag v-else severity="success" :value="t('system.dict.extDataHasValue')"/>
          </template>
        <template #body-action="{ data }">
            <Button link @click="openEditDictData(data)">
              <i class="fa-solid fa-pen-to-square mr-1"></i>
              {{ t('common.button.edit') }}
            </Button>
            <Button link severity="danger" @click="delDictData(data)">
              <i class="fa-solid fa-trash mr-1"></i>
              {{ t('common.button.delete') }}
            </Button>
          </template>
      </CrudDataTable>
    </Dialog>

    <EditDictData ref="editDictDataRef" :title="state.editDictDataTitle"
                  @query="onQuery"/>
  </div>
</template>

<script lang="ts" setup name="systemDictData">
import { computed } from 'vue';
import { t } from '../../../../../i18n';
import type { CrudColumnConfig } from '../../../../../components/crud-data-table/types';
import { formatUnix } from '../../../../../utils/formatTime';
import {reactive, ref} from 'vue';
import {showConfirm, showSuccess} from '../../../../../utils/message';
import EditDictData from './EditDictData.vue';

import {globalDictionaryDataPagePost, globalDictionaryDataDeletePost} from '../../../../../api/globalDictionaryData';
import {GlobalDictionaryDataEntity} from '../../../../../api/_shared/data-contracts';
import {isEnabled} from '../../../../../utils/isEnabled';
import {usePrimeTablePage} from '../../../../../composables';

import CrudDataTable from '../../../../../components/crud-data-table/index.vue';

const tagSeverityMap: Record<string, string | undefined> = {
  success: 'success',
  info: 'info',
  warning: 'warn',
  danger: 'danger',
  default: undefined,
};

const editDictDataRef = ref();
const state = reactive({
  dialogVisible: false,
  loading: false,
  dictDataData: [] as Array<GlobalDictionaryDataEntity>,
  queryParams: {
    value: undefined as string | undefined,
    code: undefined as string | undefined,
    dictionaryTypeId: '',
  },
  editDictDataTitle: '',
});

const tableParams = ref({
  page: 1,
  pageSize: 10,
  total: 0 as any,
});

const openDialog = async (row: any) => {
  state.queryParams.dictionaryTypeId = String(row.id);
  state.queryParams.value = undefined;
  state.queryParams.code = undefined;
  state.dictDataData = [];
  tableParams.value.page = 1;
  tableParams.value.total = 0;
  state.dialogVisible = true;
  await onQuery();
};

let querySequence = 0;
const onQuery = async () => {
  const sequence = ++querySequence;
  state.loading = true;
  try {
    const res = await globalDictionaryDataPagePost({...state.queryParams, ...tableParams.value});
    if (sequence === querySequence) {
      state.dictDataData = res.data.data?.items ?? [];
      tableParams.value.total = res.data.data?.total ?? 0;
    }
  } finally {
    if (sequence === querySequence) state.loading = false;
  }
};

const resetQuery = () => {
  state.queryParams.value = undefined;
  state.queryParams.code = undefined;
  onQuery();
};

const openAddDictData = () => {
  state.editDictDataTitle = t('system.dict.addDictData');
  editDictDataRef.value.openDialog({isEnabled: true, orderNo: 100, dictionaryTypeId: state.queryParams.dictionaryTypeId});
};

const openEditDictData = (row: any) => {
  state.editDictDataTitle = t('system.dict.editDictData');
  editDictDataRef.value.openDialog(row);
};

const delDictData = async (row: any) => {
  if (!await showConfirm(`${t('system.dict.deleteDictDataConfirm')}：【${row.value}】?`, t('common.message.tip'), {type: 'danger'})) return;
  await globalDictionaryDataDeletePost({id: row.id});
  onQuery();
  showSuccess(t('common.message.deleteSuccess'));
};

const onPage = usePrimeTablePage(tableParams, onQuery)

defineExpose({openDialog});

const tableColumns = computed<CrudColumnConfig[]>(() => [
  { field: 'value', header: t('system.dict.dictValue'), width: '140px', bodyKey: 'value' },
  { field: 'code', header: t('common.label.code'), width: '90px' },
  { field: 'isEnabled', header: t('common.label.status'), width: '70px', align: 'center', bodyKey: 'isEnabled' },
  { field: 'orderNo', header: t('common.label.sort'), width: '70px', numeric: true },
  { field: 'createdTime', header: t('common.label.createTime'), width: '120px', align: 'center', bodyKey: 'createdTime' },
  { field: 'remark', header: t('common.label.remark') },
  { field: 'extData', header: t('system.dict.extData'), width: '90px', bodyKey: 'extData' },
  { field: 'action', header: t('common.table.action'), width: '140px', align: 'center', bodyKey: 'action' },
]);
</script>
