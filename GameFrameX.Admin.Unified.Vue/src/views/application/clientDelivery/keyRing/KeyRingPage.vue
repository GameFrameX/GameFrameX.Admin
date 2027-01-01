<template>
  <div class="key-ring">
    <Card>
      <template #content>
        <SearchForm
            v-model="queryParams"
            :fields="searchFields"
            :defaultSearchKey="false"
            showAdd @add="actionDialog?.open('add')"
            :authPrefix="ring.permission"
            @query="onQuery"
        />
      </template>
    </Card>
    <Card style="margin-top: 8px">
      <template #content>
        <CrudDataTable :value="tableData" v-block-loading="loading" showGridlines stripedRows rowKey="id"
                       :totalRecords="tableParams.total" :rows="tableParams.pageSize"
                       :rowsPerPageOptions="[10, 20, 50, 100]"
                       :authPrefix="ring.permission"
                       :customActions="customActions"
                       actionColumnWidth="280px"
                       :columns="columns"
                       :exportQuery="queryParams"
                       @page="onPage">
          <template #body-kid="{ data }">
            <span class="key-kid font-mono" :title="data.kid">{{ data.kid }}</span>
          </template>
          <template #body-secret="{ data }">
            <span class="key-kid font-mono">{{ data.secret }}</span>
          </template>
          <template #body-notBeforeTime="{ data }">
            <span class="tabular-nums" v-if="data.notBeforeTime">{{ formatUnix(data.notBeforeTime) }}</span>
            <Tag v-else severity="info" :value="t('message.keyRing.immediate')"/>
          </template>
          <template #body-expireTime="{ data }">
            <span class="tabular-nums" v-if="data.expireTime">{{ formatUnix(data.expireTime) }}</span>
            <Tag v-else severity="info" :value="t('message.keyRing.never')"/>
          </template>
          <template #body-rotatedTime="{ data }">
            <span class="tabular-nums" v-if="data.rotatedTime">{{ formatUnix(data.rotatedTime) }}</span>
            <span v-else>-</span>
          </template>
          <template #body-isEnabled="{ data }">
            <Tag v-if="data.isEnabled" severity="success" :value="t('message.menu.catalogAction.enable')"/>
            <Tag v-else severity="danger" :value="t('message.menu.catalogAction.disable')"/>
          </template>
          <template #body-createdTime="{ data }"><span class="tabular-nums">{{ formatUnix(data.createdTime) }}</span></template>
        </CrudDataTable>
        <div class="key-tip">
          <i class="fa-solid fa-shield-halved"></i>
          {{ ring.algorithm }}
          <span v-if="kind === 'session'">{{ t('message.keyRing.automatic') }}</span>
          {{ t('message.keyRing.overlap') }}
        </div>
      </template>
    </Card>
    <KeyActionDialog ref="actionDialog" :kind="kind" @completed="onCompleted" />
    <RevealDialog ref="revealDialog" :algorithm="ring.algorithm" />
  </div>
</template>

<script lang="ts" setup>
import { t } from '../../../../i18n'
import { keyRings, type KeyKind, type KeyReveal, type KeyRow } from './keyRing'
import KeyActionDialog from './KeyActionDialog.vue'
import RevealDialog from './RevealDialog.vue'
import {showConfirm, showSuccess} from '../../../../utils/message'
import { computed, ref } from 'vue'
import SearchForm from '../../../../components/search-form/index.vue'
import CrudDataTable from '../../../../components/crud-data-table/index.vue'
import type { CrudAction } from '../../../../components/crud-data-table/types'
import type { CrudColumnConfig } from '../../../../components/crud-data-table/types'
import { useCrudTable } from '../../../../composables/useCrudTable'
import { usePrimeTablePage } from '../../../../composables'
import { formatUnix } from '../../../../utils/formatTime'

const { kind } = defineProps<{ kind: KeyKind }>()
const ring = keyRings[kind]
const actionDialog = ref<InstanceType<typeof KeyActionDialog>>()
const revealDialog = ref<InstanceType<typeof RevealDialog>>()

const searchFields = computed(() => [
  {
    key: 'isActive', label: t('message.common.label.status'), type: 'select' as const, placeholder: t('message.common.label.status'),
    options: [
      { label: t('message.menu.catalogAction.enable'), value: true },
      { label: t('message.menu.catalogAction.disable'), value: false },
    ],
  },
])

const {
  loading,
  tableData,
  queryParams,
  tableParams,
  onQuery,
} = useCrudTable({
  api: {
    pageApi: ring.page,
  },
  immediate: true,
})

const onPage = usePrimeTablePage(tableParams, onQuery)

function onCompleted(data?: KeyReveal) {
  if (data) revealDialog.value?.open(data)
  onQuery()
}

async function setEnabled(row: KeyRow, enabled: boolean) {
  await (enabled ? ring.enable : ring.disable)({ id: row.id })
  showSuccess(t('message.common.message.success'))
  onQuery()
}

function onDisable(row: KeyRow) {
  const warning = kind === 'session' ? 'message.keyRing.sessionWarning' : 'message.keyRing.signatureWarning'
  return showConfirm(t(warning, { kid: row.kid }), t('message.menu.catalogAction.disable'), {
    type: 'danger',
    onAccept: () => setEnabled(row, false),
  })
}

const columns = computed<CrudColumnConfig[]>(() => [
  { field: 'id', header: t('message.common.label.id'), width: '190px', numeric: true, responsivePriority: 2 },
  { field: 'kid', header: 'Key ID', width: '260px', bodyKey: 'kid' },
  { field: 'secret', sensitive: true, header: t('message.keyRing.secret'), width: '110px', align: 'center', bodyKey: 'secret' },
  { field: 'notBeforeTime', responsivePriority: 2, header: t('message.keyRing.start'), width: '170px', align: 'center', bodyKey: 'notBeforeTime' },
  { field: 'expireTime', header: t('message.keyRing.expiration'), width: '170px', align: 'center', bodyKey: 'expireTime' },
  { field: 'rotatedTime', responsivePriority: 2, header: t('message.keyRing.rotation'), width: '170px', align: 'center', bodyKey: 'rotatedTime' },
  { field: 'isEnabled', header: t('message.common.label.status'), width: '90px', align: 'center', bodyKey: 'isEnabled' },
  { field: 'createdTime', responsivePriority: 2, header: t('message.common.label.createTime'), width: '170px', align: 'center', bodyKey: 'createdTime' },
])

const customActions = computed<CrudAction[]>(() => [
  { auth: 'rotate', label: t('message.menu.catalogAction.rotate'), icon: 'fa-solid fa-rotate', onClick: () => actionDialog.value?.open('rotate') },
  { auth: 'renew', label: t('message.menu.catalogAction.renew'), icon: 'fa-solid fa-calendar-plus', onClick: (row: KeyRow) => actionDialog.value?.open('renew', row) },
  { auth: 'enable', label: t('message.menu.catalogAction.enable'), icon: 'fa-solid fa-toggle-on', severity: 'success', onClick: (row: KeyRow) => setEnabled(row, true), visible: (row: KeyRow) => !row.isEnabled },
  { auth: 'disable', label: t('message.menu.catalogAction.disable'), icon: 'fa-solid fa-toggle-off', severity: 'warn', onClick: onDisable, visible: (row: KeyRow) => !!row.isEnabled },
])
</script>

<style scoped>
.key-kid {
  max-width: 260px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-size: 12px;
  color: var(--p-text-muted-color);
}

.key-tip {
  margin-top: 8px;
  padding: 8px 12px;
  background: var(--p-content-hover-background);
  border-radius: 6px;
  font-size: 12px;
  color: var(--p-text-muted-color);
}

.key-tip i {
  margin-right: 6px;
  color: var(--p-primary-color);
}
</style>
