<template>
  <div class="sys-dict-container">
    <Card>
      <template #content>
        <SearchForm
            v-model="state.queryParams"
            :fields="searchFields"
            :defaultSearchKey="false"
            :showAdd="true"
            authPrefix="systemDictionaryType"
            @query="onQuery"
            @reset="resetQuery"
            @add="openAddDictType"
        />
      </template>
    </Card>

    <Card style="margin-top: 8px">
      <template #content>
        <CrudDataTable :columns="tableColumns" :showColumnConfig="false" :value="state.dictTypeData" v-block-loading="state.loading" showGridlines stripedRows
                       style="width: 100%"
                       :totalRecords="tableParams.total"
                       :rows="tableParams.pageSize"
                       :rowsPerPageOptions="[10, 20, 50, 100]"
                       @page="onPage">
          <template #body-isEnabled="{ data }">
              <Tag v-if="isEnabled(data)" severity="success" :value="t('common.label.enable')"/>
              <Tag v-else severity="danger" :value="t('common.label.disable')"/>
            </template>
          <template #body-createdTime="{ data }">{{ formatUnix(data['createdTime']) }}</template>
          <template #body-action="{ data }">
              <Button link @click="openEditDictType(data)" v-auth="'systemDictionaryType:update'">
                <i class="fa-solid fa-pen-to-square mr-1"></i>
                {{ t('common.button.edit') }}
              </Button>
              <Button link @click="openDictDataDialog(data)" v-auth="'systemDictionaryType:page'">
                <i class="fa-solid fa-note-sticky mr-1"></i>
                {{ t('system.dict.dictValueList') }}
              </Button>
              <Button link severity="danger" @click="delDictType(data)" v-auth="'systemDictionaryType:delete'">
                <i class="fa-solid fa-trash mr-1"></i>
                {{ t('common.button.delete') }}
              </Button>
            </template>
        </CrudDataTable>
      </template>
    </Card>

    <EditDictType ref="editDictTypeRef" :title="state.editDictTypeTitle" @query="onQuery"/>
    <DictDataDialog ref="dictDataDialogRef"/>
  </div>
</template>

<script lang="ts" setup name="systemDict">
import { t } from '/@/i18n';
import type { CrudColumnConfig } from '/@/components/crud-data-table/types';
import { formatUnix } from '/@/utils/formatTime';
import {computed, onMounted, reactive, ref} from 'vue';
import {showConfirm, showSuccess} from '../../../../utils/message.ts';
import EditDictType from '/@/views/platform/system/dict/component/EditDictType.vue';
import DictDataDialog from '/@/views/platform/system/dict/component/DictDataDialog.vue';

import {globalDictionaryTypePagePost, globalDictionaryTypeDeletePost} from '../../../../api/globalDictionaryType';
import {GlobalDictionaryTypeEntity} from '../../../../api/_shared/data-contracts.ts';
import {isEnabled} from '../../../../utils/isEnabled.ts';
import {usePrimeTablePage} from '../../../../composables';

import CrudDataTable from '/@/components/crud-data-table/index.vue';
import SearchForm from '/@/components/search-form/index.vue';

const editDictTypeRef = ref<InstanceType<typeof EditDictType>>();
const dictDataDialogRef = ref<InstanceType<typeof DictDataDialog>>();
const searchFields = computed(() => [
  {key: 'name', label: t('system.dict.dictName'), type: 'input' as const, placeholder: t('system.dict.dictName')},
  {key: 'code', label: t('system.dict.dictCode'), type: 'input' as const, placeholder: t('system.dict.dictCode')},
]);

const state = reactive({
  loading: false,
  dictTypeData: [] as Array<GlobalDictionaryTypeEntity>,
  queryParams: {
    name: undefined as string | undefined,
    code: undefined as string | undefined,
  },
  editDictTypeTitle: '',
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
  state.loading = true;
  try {
    let params = Object.assign({}, state.queryParams, tableParams.value);
    var res = await globalDictionaryTypePagePost(params);
    state.dictTypeData = res.data.data?.items ?? [];
    tableParams.value.total = res.data.data?.total;
  } finally {
    state.loading = false;
  }
};

const resetQuery = () => {
  tableParams.value.page = 1;
};

const openAddDictType = () => {
  state.editDictTypeTitle = t('system.dict.addDict');
  editDictTypeRef.value?.openDialog({isEnabled: true, orderNo: 100});
};

const openEditDictType = (row: any) => {
  state.editDictTypeTitle = t('system.dict.editDict');
  editDictTypeRef.value?.openDialog(row);
};

const openDictDataDialog = (row: any) => {
  dictDataDialogRef.value?.openDialog(row);
};

const delDictType = async (row: any) => {
  if (!await showConfirm(`${t('system.dict.deleteDictConfirm')}：【${row.name}】?`, t('common.message.tip'), {type: 'danger'})) return;
  await globalDictionaryTypeDeletePost({id: row.id});
  onQuery();
  showSuccess(t('common.message.deleteSuccess'));
};

const onPage = usePrimeTablePage(tableParams, onQuery)

const tableColumns = computed<CrudColumnConfig[]>(() => [
  { field: 'name', header: t('system.dict.dictName') },
  { field: 'code', header: t('system.dict.dictCode') },
  { field: 'isEnabled', header: t('common.label.status'), width: '70px', align: 'center', bodyKey: 'isEnabled' },
  { field: 'orderNo', header: t('common.label.sort'), width: '70px', numeric: true },
  { field: 'createdTime', header: t('common.label.createTime'), align: 'center', bodyKey: 'createdTime' },
  { field: 'remark', header: t('common.label.remark') },
  { field: 'action', header: t('common.table.action'), width: '200px', align: 'center', bodyKey: 'action' },
]);
</script>
