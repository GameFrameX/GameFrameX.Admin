<template>
  <div class="sys-role-container">
    <Card>
      <template #content>
        <div class="flex flex-wrap gap-3 align-items-end">
          <div class="flex flex-column gap-1">
            <label>{{ t('system.role.roleName') }}</label>
            <InputText v-model="state.queryParams.name" :placeholder="t('system.role.roleName')" />
          </div>
          <div class="flex flex-column gap-1">
            <label>{{ t('system.role.roleCode') }}</label>
            <InputText v-model="state.queryParams.code" :placeholder="t('system.role.roleCode')" />
          </div>
          <div class="flex gap-2">
            <Button v-auth="'systemRole:page'" @click="onQuery">
              <i :class="faMagnifyingGlass" class="mr-1"></i>
              {{ t('common.button.search') }}
            </Button>
            <Button severity="secondary" @click="resetQuery">
              <i :class="faArrowsRotate" class="mr-1"></i>
              {{ t('common.button.reset') }}
            </Button>
          </div>
          <div>
            <Button v-auth="'systemRole:add'" @click="openAddRole">
              <i :class="faPlus" class="mr-1"></i>
              {{ t('common.button.add') }}
            </Button>
          </div>
        </div>
      </template>
    </Card>

    <Card style="margin-top: 8px">
      <template #content>
        <CrudDataTable :columns="tableColumns" :showColumnConfig="false" :value="state.roleData" style="width: 100%" v-block-loading="state.loading" showGridlines
                       :totalRecords="state.tableParams.total"
                       :rows="state.tableParams.pageSize"
                       :rowsPerPageOptions="[10, 20, 50, 100]"
                       :first="(state.tableParams.page - 1) * state.tableParams.pageSize"
                       @page="onPageChange">
          <template #body-dataScope="{ data }">
              <Tag v-if="data.dataScope === 1">{{ t('system.role.allData') }}</Tag>
              <Tag v-else-if="data.dataScope === 2">{{ t('system.role.deptAndBelowData') }}</Tag>
              <Tag v-else-if="data.dataScope === 3">{{ t('system.role.deptData') }}</Tag>
              <Tag v-else-if="data.dataScope === 4">{{ t('system.role.selfData') }}</Tag>
              <Tag v-else-if="data.dataScope === 5">{{ t('system.role.customData') }}</Tag>
            </template>
          <template #body-status="{ data }">
              <Tag v-if="isEnabled(data)" severity="success">{{ t('common.label.enable') }}</Tag>
              <Tag v-else severity="danger">{{ t('common.label.disable') }}</Tag>
            </template>
          <template #body-createdTime="{ data }">{{ formatUnix(data['createdTime']) }}</template>
          <template #body-action="{ data }">
              <Button size="small" link v-auth="'systemRole:update'" @click="openEditRole(data)">
                <i :class="faPenToSquare" class="mr-1"></i>
                {{ t('common.button.edit') }}
              </Button>
              <Button size="small" link @click="toggleMenu($event, data)">
                <i :class="faEllipsisVertical" class="mr-1"></i>
              </Button>
            </template>
        </CrudDataTable>
      </template>
    </Card>

    <Menu ref="menuRef" :model="contextMenuItems" :popup="true" />

    <EditRole ref="editRoleRef" :title="state.editRoleTitle" @query="onQuery"/>
  </div>
</template>

<script lang="ts" setup name="systemRole">
import { t } from '/@/i18n';
import type { CrudColumnConfig } from '/@/components/crud-data-table/types';
import { formatUnix } from '/@/utils/formatTime';
import { faArrowsRotate, faEllipsisVertical, faMagnifyingGlass, faPenToSquare, faPlus } from '../../../../utils/icons.ts';

import {computed, onMounted, reactive, ref} from 'vue';
import {showConfirm, showSuccess} from '../../../../utils/message.ts';
import {auth} from '../../../../utils/authFunction.ts';
import EditRole from '/@/views/platform/system/role/component/EditRole.vue';

import {rolePagePost, roleDeletePost} from '../../../../api/role';
import {RoleEntity} from '../../../../api/_shared/data-contracts.ts';
import {isEnabled} from '../../../../utils/isEnabled.ts';

import Card from 'primevue/card';
import InputText from 'primevue/inputtext';
import Button from 'primevue/button';
import Tag from 'primevue/tag';
import CrudDataTable from '/@/components/crud-data-table/index.vue';
import Menu from 'primevue/menu';

const editRoleRef = ref<InstanceType<typeof EditRole>>();
const menuRef = ref();
const contextMenuRow = ref<any>(null);

const contextMenuItems = computed(() => [
  {
    label: t('common.button.delete') + t('system.role.roleName'),
    icon: 'fa-solid fa-trash',
    command: () => {
      if (contextMenuRow.value) delRole(contextMenuRow.value);
    },
    disabled: !auth('systemRole:delete'),
  },
]);

const toggleMenu = (event: Event, row: any) => {
  contextMenuRow.value = row;
  menuRef.value.toggle(event);
};

const state = reactive({
  loading: false,
  roleData: [] as Array<RoleEntity>,
  queryParams: {
    name: undefined,
    code: undefined,
  },
  tableParams: {
    page: 1,
    pageSize: 10,
    total: 0 as any,
  },
  editRoleTitle: '',
});

onMounted(async () => {
  onQuery();
});

const onQuery = async () => {
  state.loading = true;
  let params = Object.assign(state.queryParams, state.tableParams);
  var res = await rolePagePost(params);
  state.roleData = res.data.data?.items ?? [];
  state.tableParams.total = res.data.data?.total;
  state.loading = false;
};

const resetQuery = () => {
  state.queryParams.name = undefined;
  state.queryParams.code = undefined;
  onQuery();
};

const openAddRole = () => {
  state.editRoleTitle = t('system.role.addRole');
  editRoleRef.value?.openDialog({id: undefined, isEnabled: true, orderNo: 100});
};

const openEditRole = async (row: any) => {
  state.editRoleTitle = t('system.role.editRole');
  editRoleRef.value?.openDialog(row);
};

const delRole = async (row: any) => {
  const confirmed = await showConfirm(`${t('system.role.deleteRoleConfirm')}：【${row.name}】?`, t('common.message.tip'), {type: 'danger'})
  if (!confirmed) return
  await roleDeletePost({id: row.id});
  onQuery();
  showSuccess(t('common.message.deleteSuccess'));
};

const onPageChange = (event: any) => {
  state.tableParams.pageSize = event.rows;
  state.tableParams.page = Math.floor(event.first / event.rows) + 1;
  onQuery();
};

const tableColumns = computed<CrudColumnConfig[]>(() => [
  { field: 'name', header: t('system.role.roleName') },
  { field: 'code', header: t('system.role.roleCode') },
  { field: 'dataScope', header: t('system.role.dataScope'), bodyKey: 'dataScope' },
  { field: 'orderNo', header: t('common.label.sort'), width: '70px', numeric: true },
  { field: 'status', header: t('common.label.status'), width: '70px', bodyKey: 'status' },
  { field: 'createdTime', header: t('common.label.createTime'), bodyKey: 'createdTime' },
  { field: 'remark', header: t('common.label.remark') },
  { field: 'action', header: t('common.table.action'), width: '110px', bodyKey: 'action' },
]);
</script>
