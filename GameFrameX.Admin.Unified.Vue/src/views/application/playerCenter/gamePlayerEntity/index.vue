<template>
  <div class="gamePlayerEntity-container">
    <Card>
      <template #content>
        <SearchForm
            v-model="queryParams"
            :fields="searchFields"
            :labelWidth="'100px'"
            :showAdd="true"
            authPrefix="gamePlayerEntity"
            :defaultSearchKey="false"
            @query="onQuery"

            @add="openAddGamePlayerEntity"
        >
          <template #field-rechargeMin="{ model }">
            <div class="flex gap-2 w-full">
              <InputNumber v-model="model.rechargeMin" :placeholder="t('message.gameBusiness.player.startValue')" class="w-full" />
              <InputNumber v-model="model.rechargeMax" :placeholder="t('message.gameBusiness.player.endValue')" class="w-full" />
            </div>
          </template>
        </SearchForm>
      </template>
    </Card>
    <Card style="margin-top: 8px">
      <template #content>
        <CrudDataTable :value="tableData" v-block-loading="loading" showGridlines stripedRows rowKey="id"
                       :totalRecords="tableParams.total" :rows="tableParams.pageSize"
                       :rowsPerPageOptions="[10, 20, 50, 100, 200, 500]"
                       authPrefix="gamePlayerEntity"
                       :actions="actions"
                       :customActions="customActions"
                       actionColumnWidth="300px"
                       :columns="columns"
                       :exportQuery="queryParams"
                       @page="onPage">
          <template #body-areaId="{ data }">
            {{ getAreaName(data.areaId) }}
          </template>
          <template #body-createdTime="{ data }">{{ formatUnix(data.createdTime) }}</template>
          <template #body-isSandbox="{ data }">
            <Tag v-if="data.isSandbox" :value="t('message.gameBusiness.yes')" severity="danger" />
            <Tag v-else :value="t('message.gameBusiness.no')" />
          </template>
          <template #body-lastLoginTime="{ data }">{{ formatUnix(data.lastLoginTime) }}</template>
        </CrudDataTable>
        <editDialog ref="editDialogRef" :title="editTitle" @reloadTable="onQuery" />
      </template>
    </Card>
  </div>
</template>

<script lang="ts" setup="" name="gamePlayerEntity">
import {ref, computed, onMounted} from 'vue'
import { showConfirm, showSuccess } from '../../../../utils/message.ts'
import CrudDataTable from '/@/components/crud-data-table/index.vue'
import type { CrudAction } from '../../../../components/crud-data-table/types.ts'
import type { CrudColumnConfig } from '../../../../components/crud-data-table/types.ts'
import { formatUnix } from '../../../../utils/formatTime.ts'
import { useCrudTable } from '../../../../composables/useCrudTable.ts'
import {usePrimeTablePage} from '../../../../composables'

import editDialog from '/@/views/application/playerCenter/gamePlayerEntity/component/EditDialog.vue'
import { gamePlayerPagePost, gamePlayerSyncPost, gamePlayerUpdateToSandBoxPost, gamePlayerUpdateToUnSandBoxPost } from '../../../../api/gamePlayer'
import { gameAreaSelectStringPost } from '../../../../api/gameArea'
import {MAX_SELECT_SIZE} from '../../../../constants/pagination.ts'

const editDialogRef = ref()
const editTitle = ref('')

const searchFields = computed(() => [
  { key: 'userId', label: t('message.gameBusiness.user.userId'), type: 'input', placeholder: t('message.gameBusiness.player.pleaseEnterUserId') },
  { key: 'playerId', label: t('message.gameBusiness.redeemcode.playerId'), type: 'input', placeholder: t('message.gameBusiness.redeemcode.pleaseEnterPlayerId') },
  { key: 'areaId', label: t('message.gameBusiness.player.areaName'), type: 'select', options: areaOptions.value, optionLabel: 'label', optionValue: 'id', placeholder: t('message.gameBusiness.order.pleaseSelectArea'), advanced: true },
  { key: 'isSandbox', label: t('message.gameBusiness.player.sandboxUser'), type: 'switch', advanced: true },
  { key: 'rechargeMin', label: t('message.gameBusiness.player.rechargeRange'), type: 'input', advanced: true },
  { key: 'name', label: t('message.gameBusiness.player.playerName'), type: 'input', placeholder: t('message.gameBusiness.player.pleaseEnterPlayerName'), advanced: true },
  { key: 'registerTime', label: t('message.gameBusiness.player.registerTimeRange'), type: 'dateRange', placeholder: t('message.gameBusiness.startTime'), advanced: true },
  { key: 'lastLoginTime', label: t('message.gameBusiness.player.lastLoginTimeRange'), type: 'dateRange', placeholder: t('message.gameBusiness.startTime'), advanced: true },
])

const {
  loading,
  tableData,
  queryParams,
  tableParams,
  onQuery,
} = useCrudTable({
  api: { pageApi: gamePlayerPagePost },
  immediate: true,
})

const onPage = usePrimeTablePage(tableParams, onQuery)

const openAddGamePlayerEntity = () => {
  editTitle.value = t('message.gameBusiness.player.addPlayer')
  editDialogRef.value.openDialog({})
}

const openEditGamePlayerEntity = (row: any) => {
  editTitle.value = t('message.gameBusiness.player.editPlayer')
  editDialogRef.value.openDialog(row)
}

// 设置为沙盒用户
const onSandBoxGamePlayerEntity = async (row: any) => {
  const confirmed = await showConfirm(t('message.gameBusiness.player.confirmSetSandbox'), t('message.common.message.tip'))
  if (!confirmed) return
  await gamePlayerUpdateToSandBoxPost(row)
  onQuery()
  showSuccess(t('message.common.message.success'))
}

// 设置为非沙盒用户
const onUnSandBoxGamePlayerEntity = async (row: any) => {
  const confirmed = await showConfirm(t('message.gameBusiness.player.confirmUnsetSandbox'), t('message.common.message.tip'))
  if (!confirmed) return
  await gamePlayerUpdateToUnSandBoxPost(row)
  onQuery()
  showSuccess(t('message.common.message.success'))
}

// 同步
const onSyncGamePlayerEntity = async (row: any) => {
  const confirmed = await showConfirm(t('message.gameBusiness.player.confirmSyncFromServer'), t('message.common.message.tip'))
  if (!confirmed) return
  await gamePlayerSyncPost(row)
  onQuery()
  showSuccess(t('message.gameBusiness.player.syncSuccess'))
}

const columns = computed<CrudColumnConfig[]>(() => [
  {field: 'areaId', header: t('message.gameBusiness.player.areaName'), width: '180px', bodyKey: 'areaId'},
  {field: 'playerId', numeric: true, header: t('message.gameBusiness.redeemcode.playerId'), width: '240px'},
  {field: 'userId', header: t('message.gameBusiness.user.userId'), width: '240px'},
  {field: 'name', header: t('message.gameBusiness.name'), width: '140px'},
  {field: 'createdTime', header: t('common.label.createTime'), width: '140px', bodyKey: 'createdTime'},
  {field: 'allRecharge', header: t('message.gameBusiness.player.allRecharge'), width: '140px'},
  {field: 'currentLevelConfigId', header: t('message.gameBusiness.player.currentLevel'), width: '140px'},
  {field: 'isSandbox', header: t('message.gameBusiness.player.sandboxUser'), width: '105px', bodyKey: 'isSandbox'},
  {field: 'lastLoginTime', header: t('message.gameBusiness.player.lastLoginTime'), width: '200px', bodyKey: 'lastLoginTime'},
])

const actions = {
  edit: openEditGamePlayerEntity,
}

const customActions: CrudAction[] = [
  {
    auth: 'updateToUnSandBox',
    label: t('message.gameBusiness.player.setToNonSandbox'),
    icon: 'fa-solid fa-pen-to-square',
    onClick: onUnSandBoxGamePlayerEntity,
    visible: (row: any) => !!row.isSandbox,
  },
  {
    auth: 'updateToSandBox',
    label: t('message.gameBusiness.player.setToSandbox'),
    icon: 'fa-solid fa-pen-to-square',
    onClick: onSandBoxGamePlayerEntity,
    visible: (row: any) => !row.isSandbox,
  },
  {
    auth: 'sync',
    label: t('message.gameBusiness.sync'),
    icon: 'fa-solid fa-arrows-rotate',
    onClick: onSyncGamePlayerEntity,
  },
]


const areaList = ref<any>([])
const areaOptions = computed(() =>
  areaList.value.map((item: any) => ({ id: item.id, label: `[${item.value}]` }))
)
const getAreaName = (areaId: number) => {
  for (let i = 0; i < areaList.value.length; i++) {
    const item = areaList.value[i]
    if (item.id == areaId) {
      return item.label
    }
  }
  return areaId
}

const getAreaList = async () => {
  const res = await gameAreaSelectStringPost({ pageSize: MAX_SELECT_SIZE })
  areaList.value = res.data.data ?? []
}

// Reset dependent filter selections when current app changes

onMounted(async () => {
  await getAreaList()
})
</script>
