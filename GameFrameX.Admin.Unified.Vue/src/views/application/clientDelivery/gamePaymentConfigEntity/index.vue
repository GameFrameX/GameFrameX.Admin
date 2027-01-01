<template>
  <div class="gamePaymentConfigEntity-container">
    <Card>
      <template #content>
        <div class="payment-scope-toolbar">

          <Select
            filter
            showClear
            v-model="selectedPackageId"
            :options="packageOptions"
            optionLabel="label"
            optionValue="value"
            :placeholder="t('message.client.packageName')"
            class="payment-scope-pkg"
          />

          <Button label="应用支付配置汇总" text @click="openMatrix" />
        </div>
        <Dialog v-model:visible="matrixVisible" header="应用支付配置汇总" modal style="width:min(1080px, 96vw)">
          <DataTable :value="matrixRows" scrollable scrollHeight="65vh" size="small" stripedRows class="payment-matrix">
            <Column field="name" header="分包" frozen />
            <Column field="environment" header="环境" />
            <Column v-for="c in channelOptions" :key="c.value" :field="c.value" :header="c.label" />
          </DataTable>
        </Dialog>
      </template>
    </Card>

    <Card>
      <template #content>
        <SearchForm
          v-model="queryParams"
          :fields="searchFields"
          :defaultSearchKey="true"
          authPrefix="gamePaymentConfigEntity"
          :showAdd="true"
          @query="onQuery"
          @add="openAddPaymentConfig"
        />
      </template>
    </Card>

    <Card style="margin-top: 8px">
      <template #content>
        <CrudDataTable
          :value="tableData"
          v-block-loading="loading"
          showGridlines
          stripedRows
          style="width: 100%"
          :totalRecords="tableParams.total"
          :rows="tableParams.pageSize"
          :rowsPerPageOptions="[10, 20, 50, 100]"
          authPrefix="gamePaymentConfigEntity"
          :actions="actions"
          :customActions="customActions"
          actionColumnWidth="260px"
          :columns="columns"
          :exportQuery="queryParams"
          @page="onPage"
          showIdColumn
          idColumnWidth="120px"
        >

          <template #body-packageId="{ data }">{{ paymentScopeLabel(data) }}</template>
          <template #body-payChannel="{ data }">
            <Tag :value="formatChannel(data.payChannel)"/>
          </template>
          <template #body-isSandbox="{ data }">
            <Tag v-if="data.isSandbox" severity="warn" value="Sandbox"/>
            <Tag v-else severity="success" value="Prod"/>
          </template>
          <template #body-isEnabled="{ data }">
            <Tag v-if="data.isEnabled !== false" severity="success" value="启用"/>
            <Tag v-else severity="danger" value="禁用"/>
          </template>
          <template #body-createdTime="{ data }">{{ formatUnix(data.createdTime) }}</template>
        </CrudDataTable>

        <editDialog ref="editDialogRef" :title="editTitle" :packageMap="packageMap" @reloadTable="onQuery"/>
      </template>
    </Card>
  </div>
</template>

<script lang="ts" setup name="gameGamePaymentConfigEntity">
import CrudDataTable from '../../../../components/crud-data-table/index.vue'
import type {CrudAction, CrudColumnConfig} from '../../../../components/crud-data-table/types'
import SearchForm from '../../../../components/search-form/index.vue'
import commonFunction from '../../../../utils/commonFunction'

import {computed, onMounted, ref, watch} from 'vue'
import {showConfirm, showSuccess} from '../../../../utils/message'
import {useCrudTable} from '../../../../composables/useCrudTable'
import {usePrimeTablePage} from '../../../../composables'
import {formatUnix} from '../../../../utils/formatTime'
import { gamePaymentConfigDetailGet, gamePaymentConfigPagePost, gamePaymentConfigDeletePost as deletePaymentConfigApi, gamePaymentConfigChannelsGet } from '../../../../api/gamePaymentConfig'
import { gameAppPackageListGet } from '../../../../api/gameAppPackage'

import {createPaymentMatrix, type PackageScope, type Slot} from './paymentMatrix'
import {buildNotifyUrl} from './notifyUrl'
import editDialog from './component/EditDialog.vue'

const editDialogRef = ref()
const editTitle = ref('')
const {copyText} = commonFunction()

const matrixVisible = ref(false)
const matrixRows = ref<Record<string, string>[]>([])
const scopes = ref<PackageScope[]>([])
const openMatrix = async () => {
  await loadPackageOptions()
  const slots: Slot[] = []
  for (let page = 1; ; page++) {
    const response = await gamePaymentConfigPagePost({page, pageSize: 100})
    const batch = response.data.data?.items ?? []
    slots.push(...batch as Slot[])
    if (batch.length < 100 || slots.length >= Number(response.data.data?.total)) break
  }
  const resolve = createPaymentMatrix(scopes.value, slots)
  const labels = {configured: '已配置', disabled: '已关闭', missing: '缺失', conflict: '冲突', parentDisabled: '母包已关闭'}
  matrixRows.value = scopes.value.flatMap(pkg => [false, true].map(sandbox => {
    const row: Record<string, string> = {name: pkg.packageName, environment: sandbox ? 'Sandbox' : 'Prod'}
    for (const channel of channelOptions.value) {
      const state = resolve(pkg, channel.value, sandbox)
      row[channel.value] = state === 'inherited' ? '继承自 ' + packageMap.value[String(pkg.parentPackageId)] : labels[state]
    }
    return row
  }))
  matrixVisible.value = true
}
const selectedPackageId = ref<string>()
const packageOptions = ref<{label: string; value: string}[]>([])
const packageMap = ref<Record<string, string>>({})

const channelOptions = ref<{label: string; value: string}[]>([])

const sandboxOptions = [
  {label: 'Prod', value: false},
  {label: 'Sandbox', value: true},
]

const statusOptions = [
  {label: '启用', value: true},
  {label: '禁用', value: false},
]

const searchFields = computed(() => [
  {key: 'payChannel', label: '支付渠道', type: 'select' as const, options: channelOptions.value, placeholder: '支付渠道'},
  {key: 'isSandbox', label: '环境', type: 'select' as const, options: sandboxOptions, placeholder: '环境'},
  {key: 'isActive', label: '状态', type: 'select' as const, options: statusOptions, placeholder: '状态'},
])

const columns = computed<CrudColumnConfig[]>(() => [
  {field: 'packageId', header: t('message.client.packageName'), width: '180px', bodyKey: 'packageId'},
  {field: 'payChannel', header: '支付渠道', width: '120px', align: 'center', bodyKey: 'payChannel'},
  {field: 'isSandbox', header: '环境', width: '110px', align: 'center', bodyKey: 'isSandbox'},
  {field: 'isEnabled', header: '状态', width: '100px', align: 'center', bodyKey: 'isEnabled'},
  {field: 'configJson', header: '配置', width: '120px', align: 'center'},
  {field: 'remark', header: '备注'},
  {field: 'createdTime', header: '创建时间', width: '180px', align: 'center', bodyKey: 'createdTime'},
])

const {
  loading,
  tableData,
  queryParams,
  tableParams,
  onQuery,
} = useCrudTable({
  api: {
    pageApi: (params) => gamePaymentConfigPagePost(params),
    deleteApi: (params) => deletePaymentConfigApi({id: params.id, rowVersion: params.rowVersion}),
  },
  immediate: false,
})

queryParams.value = {
  searchKey: undefined,
  packageId: undefined,
  payChannel: undefined,
  isSandbox: undefined,
  isActive: undefined,
}
tableParams.value.pageSize = 10

const formatChannel = (channel: string) => {
  return channelOptions.value.find((item) => item.value === channel)?.label ?? channel
}

const openAddPaymentConfig = () => {


  editTitle.value = '新增支付配置'
  editDialogRef.value?.openDialog({
    packageId: selectedPackageId.value || undefined,
  })
}

const openEditPaymentConfig = async (row: any) => {
  editTitle.value = '编辑支付配置'
  const res = await gamePaymentConfigDetailGet({id: row.id})
  editDialogRef.value?.openDialog({...row, versions: res.data.data?.versions, configJson: ''})
}

const onDeletePaymentConfig = async (row: any) => {
  const name = `${formatChannel(row.payChannel)} / ${paymentScopeLabel(row)} / ${row.isSandbox ? 'Sandbox' : 'Prod'}`
  const confirmed = await showConfirm(`确定要删除支付配置：【${name}】?`, t('common.message.tip'), {type: 'danger'})
  if (!confirmed) return
  await deletePaymentConfigApi({id: row.id, rowVersion: row.rowVersion})
  onQuery()
  showSuccess(t('message.common.message.deleteSuccess'))
}

const onCopyNotifyUrl = async (row: any) => {
  await copyText(buildNotifyUrl(row))
}

const actions = {
  edit: openEditPaymentConfig,
  delete: onDeletePaymentConfig,
}

const customActions: CrudAction[] = [
  {
    auth: 'copyNotifyUrl',
    label: '复制回调地址',
    icon: 'fa-solid fa-copy',
    onClick: onCopyNotifyUrl,
  },
]

const onPage = usePrimeTablePage(tableParams, onQuery)

const paymentScopeLabel = (row: any) => packageMap.value[row.packageId] || row.packageId
const loadPackageOptions = async () => {


  try {
    const res: any = await gameAppPackageListGet({})
    const list = res.data?.data ?? []
    scopes.value = list
    packageOptions.value = (list || []).map((p: any) => {
      const pkgId = String(p.id)
      const pkgName = p.packageName || p.name || `Package ${pkgId}`
      packageMap.value[pkgId] = pkgName
      return {label: pkgName, value: pkgId}
    })
  } catch {
    scopes.value = []
    packageOptions.value = []
  }
}

const applyScopeQuery = () => {




  queryParams.value.packageId = selectedPackageId.value || undefined
  onQuery()
}

watch(selectedPackageId, () => {
  applyScopeQuery()
})

onMounted(async () => {
  await loadPackageOptions()







  try {
    const channelRes: any = await gamePaymentConfigChannelsGet()
    const channels = channelRes.data?.data ?? []
    channelOptions.value = (channels || []).map((item: any) => ({label: item.label, value: item.value}))
  } catch {
    channelOptions.value = []
  }

  applyScopeQuery()
})
</script>

<style scoped>
.payment-scope-toolbar {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  align-items: center;
}

.payment-scope-app {
  min-width: 220px;
}

.payment-scope-pkg {
  min-width: 220px;
}

.payment-inherit-message {
  margin-top: 8px;
}
</style>
