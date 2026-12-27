<template>
  <div class="gameOrderEntity-container">
    <Card>
      <template #content>
        <SearchForm
            v-model="queryParams"
            :fields="searchFields"
            :labelWidth="'110px'"
            authPrefix="gameOrderEntity"
            :defaultSearchKey="false"
            @query="onQuery"

        />
      </template>
    </Card>
    <Card v-if="auth('gameOrderEntity:summary')" style="margin-top: 8px">
      <template #header>
        <div class="flex justify-content-between align-items-center w-full">
          <span>{{ t('message.gameBusiness.order.orderSummary') }}</span>
          <Button :label="t('message.common.button.refresh')" icon="fa-solid fa-arrows-rotate" text size="small" @click="fetchSummary" />
        </div>
      </template>
      <template #content>
        <div class="grid">
          <div class="col-6 xl:col-3 surface-100 p-3 border-round">
            <div class="text-sm text-color-secondary mb-1">{{ t('message.gameBusiness.order.totalAmount') }}</div>
            <div class="text-2xl tabular-nums font-bold text-primary">{{ summaryData.totalAmount }}</div>
          </div>
          <div class="col-6 xl:col-3 surface-100 p-3 border-round">
            <div class="text-sm text-color-secondary mb-1">{{ t('message.gameBusiness.order.paidAmount') }}</div>
            <div class="text-2xl tabular-nums font-bold text-green-500">{{ summaryData.paidAmount }}</div>
          </div>
          <div class="col-6 xl:col-3 surface-100 p-3 border-round">
            <div class="text-sm text-color-secondary mb-1">{{ t('message.gameBusiness.order.totalCount') }}</div>
            <div class="text-2xl tabular-nums font-bold">{{ summaryData.totalCount }}</div>
          </div>
          <div class="col-6 xl:col-3 surface-100 p-3 border-round">
            <div class="text-sm text-color-secondary mb-1">{{ t('message.gameBusiness.order.paidCount') }}</div>
            <div class="text-2xl tabular-nums font-bold text-green-500">{{ summaryData.paidCount }}</div>
          </div>
        </div>
        <div class="grid mt-3">
          <div class="col-12 xl:col-6 surface-card p-3 border-round">
            <h5 class="mb-2">{{ t('message.gameBusiness.order.packageBreakdown') }}</h5>
            <DataTable class="package-breakdown" :value="summaryData.packageBreakdown" size="small" stripedRows>
              <Column field="sourcePackageId" headerStyle="text-align: right" bodyStyle="text-align: right" bodyClass="tabular-nums" :header="t('message.gameBusiness.order.sourcePackageId')" />
              <Column field="amount" headerStyle="text-align: right" bodyStyle="text-align: right" bodyClass="tabular-nums" :header="t('message.gameBusiness.order.totalAmount')" />
              <Column field="count" headerStyle="text-align: right" bodyStyle="text-align: right" bodyClass="tabular-nums" :header="t('message.gameBusiness.order.count')" />
            </DataTable>
          </div>
          <div class="col-12 xl:col-6 surface-card p-3 border-round">
            <h5 class="mb-2">{{ t('message.gameBusiness.order.effectivePackageBreakdown') }}</h5>
            <DataTable class="effective-package-breakdown" :value="summaryData.effectivePackageBreakdown" size="small" stripedRows>
              <Column field="effectivePackageId" headerStyle="text-align: right" bodyStyle="text-align: right" bodyClass="tabular-nums" :header="t('message.gameBusiness.order.effectivePackageId')" />
              <Column field="amount" headerStyle="text-align: right" bodyStyle="text-align: right" bodyClass="tabular-nums" :header="t('message.gameBusiness.order.totalAmount')" />
              <Column field="count" headerStyle="text-align: right" bodyStyle="text-align: right" bodyClass="tabular-nums" :header="t('message.gameBusiness.order.count')" />
            </DataTable>
          </div>
          <div class="col-12 xl:col-6 surface-card p-3 border-round">
            <h5 class="mb-2">{{ t('message.gameBusiness.order.channelBreakdown') }}</h5>
            <DataTable :value="summaryData.payChannelBreakdown" size="small" stripedRows>
              <Column field="payChannel" :header="t('message.gameBusiness.order.payChannel')" />
              <Column field="amount" headerStyle="text-align: right" bodyStyle="text-align: right" bodyClass="tabular-nums" :header="t('message.gameBusiness.order.totalAmount')" />
              <Column field="count" headerStyle="text-align: right" bodyStyle="text-align: right" bodyClass="tabular-nums" :header="t('message.gameBusiness.order.count')" />
            </DataTable>
          </div>
          <div class="col-12 xl:col-6 surface-card p-3 border-round">
            <h5 class="mb-2">{{ t('message.gameBusiness.order.statusBreakdown') }}</h5>
            <DataTable :value="summaryData.statusBreakdown" size="small" stripedRows>
              <Column field="status" :header="t('message.gameBusiness.order.orderStatus')">
                <template #body="{ data }">
                  <Tag :value="getEnumDesc(data.status, getEnumStatusData_Index)" />
                </template>
              </Column>
              <Column field="amount" headerStyle="text-align: right" bodyStyle="text-align: right" bodyClass="tabular-nums" :header="t('message.gameBusiness.order.totalAmount')" />
              <Column field="count" headerStyle="text-align: right" bodyStyle="text-align: right" bodyClass="tabular-nums" :header="t('message.gameBusiness.order.count')" />
            </DataTable>
          </div>
        </div>
      </template>
    </Card>
    <Card style="margin-top: 8px">
      <template #content>
        <RouterLink v-if="auth('gameOrderFulfillmentEntity:page')" class="inline-block mb-2" to="/commerceCenter/gameOrderFulfillmentEntity">
          {{ t('message.gameBusiness.orderFulfillment.listTitle') }}
        </RouterLink>
        <CrudDataTable :value="tableData" v-block-loading="loading" showGridlines stripedRows rowKey="id"
                       :totalRecords="tableParams.total" :rows="tableParams.pageSize"
                       :rowsPerPageOptions="[10, 20, 50, 100, 200, 500]"
                       authPrefix="gameOrderEntity"
                       :customActions="customActions"
                       :columns="columns"
                       actionColumnWidth="180px"
                       showExport exportService="gameOrder"
                       :exportQuery="queryParams"
                       @page="onPage" showIdColumn :idColumnHeader="t('message.gameBusiness.order.orderId')" idColumnWidth="160px">
          <template #body-status="{ data }">
            <Tag :value="getEnumDesc(data.status, getEnumStatusData_Index)" :severity="data.status === 3 ? undefined : 'danger'" />
          </template>
          <template #body-amount="{ data }">
            <span class="font-bold">{{ data.amount }}</span>
          </template>
          <template #body-areaId="{ data }">
            {{ getAreaName(data.areaId) }}
          </template>
          <template #body-content="{ data }">
            <div v-if="parseContentRewards(data.content).length" class="flex flex-wrap gap-1">
              <Tag v-for="(item, index) in parseContentRewards(data.content)" :key="index" severity="info">
                {{ item.id }} x{{ item.count }}
              </Tag>
            </div>
            <span v-else class="text-color-secondary">-</span>
          </template>
          <template #body-isSandbox="{ data }">
            <Tag :value="data.isSandbox ? t('message.gameBusiness.yes') : t('message.gameBusiness.no')" :severity="data.isSandbox ? 'warn' : undefined" />
          </template>
          <template #body-roleRegisterTime="{ data }">{{ formatUnix(data.roleRegisterTime) }}</template>
          <template #body-createdTime="{ data }">{{ formatUnix(data.createdTime) }}</template>
        </CrudDataTable>
        <editDialog ref="editDialogRef" :statusOptions="enumStatusOptions" :title="editGameOrderEntityTitle" @reloadTable="onQuery" />
        <detailDialog ref="detailDialogRef" :areaList="areaList" :statusOptions="getEnumStatusData_Index" />
      </template>
    </Card>
  </div>
</template>

<script lang="ts" setup="" name="gameOrderEntity">
import {ref, computed, onMounted} from 'vue'
import { ignoreObsoleteApplicationRead } from '../../../utils/http/applicationContext'
import Button from 'primevue/button'
import { auth } from '../../../utils/authFunction'
import { showConfirm, showSuccess } from '../../../utils/message.ts'
import CrudDataTable from '/@/components/crud-data-table/index.vue'
import type { CrudAction } from '../../../components/crud-data-table/types.ts'
import type { CrudColumnConfig } from '../../../components/crud-data-table/types.ts'
import { formatUnix } from '../../../utils/formatTime.ts'
import { createAction } from '../../../components/crud-data-table'
import {parseRewardItems} from '../../../components/reward-items-editor/rewardItems.ts'
import editDialog from '/@/views/commerceCenter/gameOrderEntity/component/EditDialog.vue'
import detailDialog from '/@/views/commerceCenter/gameOrderEntity/component/DetailDialog.vue'
import { gameOrderPagePost, gameOrderSendPost, gameOrderSummaryPost } from '../../../api/gameOrder'
import { systemEnumEnumDataListGet } from '../../../api/systemEnum';
import commonFunction from '../../../utils/commonFunction.ts'
import { gameAreaSelectStringPost } from '../../../api/gameArea'
import {MAX_SELECT_SIZE} from '../../../constants/pagination.ts'
import { globalPlatformSelectPost } from '../../../api/globalPlatform'
import { channelDefinitionAvailableGet } from '../../../api/channelDefinition'
import { useCrudTable } from '../../../composables/useCrudTable.ts'
import { usePrimeTablePage } from '../../../composables'

import { mapAvailableChannelDefinitions } from '../../../utils/channelDefinition.ts'

// eslint-disable-next-line @typescript-eslint/naming-convention -- TODO(命名治理): 存量 PascalCase 命名（枚举映射表/C# 风格函数式命名），待配套治理 issue 改名
const getEnumStatusData_Index = ref<any>([])

const { getEnumDesc } = commonFunction()
const editDialogRef = ref()
const detailDialogRef = ref()
const getEnumChannelData = ref<any>([])
const getEnumPlatformData = ref<any>([])
const editGameOrderEntityTitle = ref('')

const enumStatusOptions = computed(() =>
  (getEnumStatusData_Index.value || []).map((item: any) => ({ label: `[${item.value}] ${item.describe}`, value: item.value }))
)
const enumChannelOptions = computed(() =>
  (getEnumChannelData.value || []).map((item: any) => ({ label: `[${item.value}]-[${item.label}]`, value: item.value }))
)
const enumPlatformOptions = computed(() =>
  (getEnumPlatformData.value || []).map((item: any) => ({ label: `[${item.value}]-[${item.label}]`, value: item.value }))
)
const sandboxOptions = computed(() => [
  { label: t('message.gameBusiness.yes'), value: true },
  { label: t('message.gameBusiness.no'), value: false },
])

const searchFields = computed(() => [
  { key: 'status', label: t('message.gameBusiness.order.orderStatus'), type: 'select', options: enumStatusOptions.value, optionLabel: 'label', optionValue: 'value', placeholder: t('message.gameBusiness.order.pleaseSelectOrderStatus') },
  { key: 'sourcePackageId', label: t('message.gameBusiness.order.sourcePackageId'), type: 'input', placeholder: t('message.gameBusiness.order.sourcePackageId') },
  { key: 'playerId', label: t('message.gameBusiness.order.user'), type: 'input', placeholder: t('message.gameBusiness.redeemcode.pleaseEnterPlayerId') },
  { key: 'amount', label: t('message.gameBusiness.order.moneyAmount'), type: 'number', placeholder: t('message.gameBusiness.order.pleaseEnterMoneyAmount') },
  { key: 'areaId', label: t('message.gameBusiness.role.areaName'), type: 'select', options: areaOptions.value, optionLabel: 'label', optionValue: 'id', placeholder: t('message.gameBusiness.order.pleaseSelectArea'), advanced: true },
  { key: 'orderId', label: t('message.gameBusiness.order.thirdPartyOrderId'), type: 'input', placeholder: t('message.gameBusiness.order.pleaseEnterThirdPartyOrderId'), advanced: true },
  { key: 'sku', label: t('message.gameBusiness.order.commodity'), type: 'input', placeholder: t('message.gameBusiness.order.pleaseEnterCommodity'), advanced: true },
  { key: 'payChannel', label: t('message.gameBusiness.order.payChannel'), type: 'input', placeholder: t('message.gameBusiness.order.pleaseEnterPayChannel'), advanced: true },
  { key: 'channel', label: t('message.gameBusiness.order.channelDefinition'), type: 'select', options: enumChannelOptions.value, optionLabel: 'label', optionValue: 'value', placeholder: t('message.gameBusiness.order.channelDefinition'), advanced: true },
  { key: 'platform', label: t('message.gameBusiness.order.globalPlatform'), type: 'select', options: enumPlatformOptions.value, optionLabel: 'label', optionValue: 'value', placeholder: t('message.gameBusiness.order.globalPlatform'), advanced: true },
  { key: 'isSandbox', label: t('message.gameBusiness.isSandbox'), type: 'select', options: sandboxOptions.value, optionLabel: 'label', optionValue: 'value', placeholder: t('message.gameBusiness.order.pleaseSelectArea'), advanced: true },
  { key: 'accountId', label: t('message.gameBusiness.order.account'), type: 'input', placeholder: t('message.gameBusiness.order.account'), advanced: true },
  { key: 'createTimeRange', label: t('message.gameBusiness.order.timeRange'), type: 'dateRange', placeholder: t('message.gameBusiness.startTime'), advanced: true },
])

const {
  loading,
  tableData,
  queryParams,
  tableParams,
  onQuery: doQuery,
} = useCrudTable({
  api: {
    pageApi: ({total: _total, ...params}) => gameOrderPagePost(params),
  },
  immediate: false,
})

const onPage = usePrimeTablePage(tableParams, () => doQuery().catch(ignoreObsoleteApplicationRead))

const summaryData = ref<any>({
  totalAmount: 0,
  paidAmount: 0,
  totalCount: 0,
  paidCount: 0,
  effectivePackageBreakdown: [],
  packageBreakdown: [],
  payChannelBreakdown: [],
  statusBreakdown: [],
})

const loadSummary = async () => {
  if (!auth('gameOrderEntity:summary')) return
  const params = {...queryParams.value, page: tableParams.value.page, pageSize: tableParams.value.pageSize}
  const res = await gameOrderSummaryPost(params)
  summaryData.value = res.data?.data ?? summaryData.value
}

const fetchSummary = () => loadSummary().catch(ignoreObsoleteApplicationRead)

// content 是字符串载荷，内部 key 为 PascalCase（{RewardsItem: [{Id, Count}]}），渲染前归一为 camelCase
const parseContentRewards = (content: unknown) => {
  if (!content) return []
  try {
    const parsed = typeof content === 'string' ? JSON.parse(content) : content
    return parseRewardItems((parsed as any)?.RewardsItem)
  } catch {
    return []
  }
}

const queryOrders = async () => {
  await doQuery()
  await loadSummary()
}

const onQuery = () => queryOrders().catch(ignoreObsoleteApplicationRead)

const onSendGameOrderEntity = async (row: any) => {
  const confirmed = await showConfirm(t('message.gameBusiness.order.confirmDelivery'), t('message.common.message.tip'))
  if (!confirmed) return
  await gameOrderSendPost(row)
  onQuery()
  showSuccess(t('message.common.message.success'))
}

const openDetailDialog = (row: any) => {
  detailDialogRef.value?.openDialog(row)
}

const sendShowButton = (row: any) => {
  // 上报订单的外部单号也可能以 PO 开头，直连订单只看建单时落库的协议版本。
  if (row.protocolVersion > 0) return false
  for (let valueKey in getEnumStatusData_Index.value) {
    const enumItem = getEnumStatusData_Index.value[valueKey]
    if (enumItem && row.status == enumItem.value && enumItem.name == 'NotShipped') {
      return true
    }
  }
  return false
}

const columns = computed<CrudColumnConfig[]>(() => [
  {field: 'status', header: t('message.gameBusiness.order.orderStatus'), width: '100px', bodyKey: 'status'},
  {field: 'amount', numeric: true, header: t('message.gameBusiness.order.moneyAmountCents'), width: '100px', bodyKey: 'amount'},
  {field: 'areaId', header: t('message.gameBusiness.role.areaName'), width: '140px', bodyKey: 'areaId'},
  {field: 'playerId', header: t('message.gameBusiness.redeemcode.playerId'), width: '120px'},
  {field: 'accountId', header: t('message.gameBusiness.user.userId'), width: '140px'},
  {field: 'content', header: t('message.gameBusiness.order.orderContent'), width: '200px', bodyKey: 'content'},
  {field: 'sourcePackageId', header: t('message.gameBusiness.order.sourcePackageId'), numeric: true, width: '155px'},
  {field: 'effectivePackageId', header: t('message.gameBusiness.order.effectivePackageId'), numeric: true, width: '155px'},
  {field: 'payChannel', header: t('message.gameBusiness.order.payChannel'), width: '100px'},
  {field: 'sku', header: t('message.gameBusiness.order.commoditySku'), width: '100px'},
  {field: 'platform', header: t('message.gameBusiness.order.globalPlatform'), width: '80px'},
  {field: 'channel', header: t('message.gameBusiness.order.channelDefinition'), width: '100px'},
  {field: 'isSandbox', header: t('message.gameBusiness.order.isSandboxEnv'), width: '80px', bodyKey: 'isSandbox'},
  {field: 'adventureSuffix', header: t('message.gameBusiness.order.adventureSuffix'), width: '80px'},
  {field: 'orderId', header: t('message.gameBusiness.order.thirdPartyOrderId'), width: '140px'},
  {field: 'subChannel', header: t('message.gameBusiness.order.subChannel'), width: '100px'},
  {field: 'roleRegisterTime', header: t('message.gameBusiness.order.roleRegisterTime'), width: '140px', bodyKey: 'roleRegisterTime'},
  {field: 'createdTime', header: t('common.label.createTime'), width: '160px', bodyKey: 'createdTime'},
])

const customActions: CrudAction[] = [
  createAction('detail', openDetailDialog, {
    label: t('message.gameBusiness.detail'),
    icon: 'fa-solid fa-circle-info',
  }),
  createAction('send', onSendGameOrderEntity, {
    label: t('message.gameBusiness.delivery'),
    icon: 'fa-solid fa-cart-shopping',
    visible: sendShowButton,
  }),
]

const areaList = ref<any>([])
const areaOptions = computed(() =>
  areaList.value.map((item: any) => ({ id: item.id, label: `[${item.value}]-[${item.label}]` }))
)
const getAreaName = (areaId: number) => {
  for (let i = 0; i < areaList.value.length; i++) {
    const item = areaList.value[i]
    if (item.id == areaId) {
      return item.value + '-' + item.label
    }
  }
  return areaId
}

const loadAreaList = async () => {
  const res = await gameAreaSelectStringPost({ pageSize: MAX_SELECT_SIZE })
  areaList.value = res.data.data ?? []
}

const loadPage = async () => {
  getEnumStatusData_Index.value = (await systemEnumEnumDataListGet({ enumName: 'OrderStatusEnum' })).data.data ?? []
  await queryOrders()
  if (auth('gameAreaEntity:SelectString')) await loadAreaList()
  if (auth('channelDefinition:available')) {
    getEnumChannelData.value = mapAvailableChannelDefinitions((await channelDefinitionAvailableGet({pageSize: MAX_SELECT_SIZE})).data.data || [], 'code')
  }
  if (auth('globalPlatform:Select')) {
    getEnumPlatformData.value = (await globalPlatformSelectPost({pageSize: MAX_SELECT_SIZE})).data.data ?? []
  }
}

onMounted(() => loadPage().catch(ignoreObsoleteApplicationRead))
</script>
