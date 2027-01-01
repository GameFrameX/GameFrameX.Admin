<template>
  <div class="gameLoginTicketKeyEntity-container">
    <Card>
      <template #content>
        <SearchForm
            v-model="queryParams"
            :fields="searchFields"
            :defaultSearchKey="false"
            :showAdd="false"
            authPrefix="gameLoginTicketKey"
            @query="onQuery"
        />
      </template>
    </Card>
    <Card style="margin-top: 8px">
      <template #content>
        <CrudDataTable :value="tableData" v-block-loading="loading" showGridlines stripedRows rowKey="id"
                       :totalRecords="tableParams.total" :rows="tableParams.pageSize"
                       :rowsPerPageOptions="[10, 20, 50, 100]"
                       authPrefix="gameLoginTicketKey"
                       :customActions="customActions"
                       actionColumnWidth="230px"
                       showIdColumn
                       idColumnWidth="120px"
                       :columns="columns"
                       :exportQuery="queryParams"
                       @page="onPage">
          <template #body-publicKeyPem="{ data }">
            <div class="key-pem font-mono" :title="data.publicKeyPem">{{ data.publicKeyPem }}</div>
          </template>
          <template #body-notBeforeTime="{ data }">
            <span v-if="data.notBeforeTime">{{ formatUnix(data.notBeforeTime) }}</span>
          </template>
          <template #body-expireTime="{ data }">
            <span v-if="data.expireTime">{{ formatUnix(data.expireTime) }}</span>
            <Tag v-else severity="info" value="永不过期"/>
          </template>
          <template #body-isEnabled="{ data }">
            <Tag v-if="data.isEnabled" severity="success" value="启用"/>
            <Tag v-else severity="danger" value="禁用"/>
          </template>
          <template #body-createdTime="{ data }">{{ formatUnix(data.createdTime) }}</template>
        </CrudDataTable>
        <div class="key-tip">
          <i class="fa-solid fa-shield-halved"></i>
          出于安全考虑，签名私钥仅在服务端保存，此页面只展示公钥与元数据；密钥默认永不过期，可在轮换时指定到期日，到期的旧密钥被自然排除。
        </div>
      </template>
    </Card>
    <rotateDialog ref="rotateDialogRef" :onRotate="onRotateSubmit"/>
  </div>
</template>

<script lang="ts" setup name="gameLoginTicketKeyEntity">
import {showConfirm, showSuccess} from '../../../../utils/message'
import {computed, ref} from 'vue'
import SearchForm from '../../../../components/search-form/index.vue'
import CrudDataTable from '../../../../components/crud-data-table/index.vue'
import type {CrudAction} from '../../../../components/crud-data-table/types'
import type {CrudColumnConfig} from '../../../../components/crud-data-table/types'
import {useCrudTable} from '../../../../composables/useCrudTable'
import {usePrimeTablePage} from '../../../../composables'
import {formatUnix} from '../../../../utils/formatTime'
import { gameLoginTicketKeyPagePost, gameLoginTicketKeyRotatePost, gameLoginTicketKeyEnablePost, gameLoginTicketKeyDisablePost } from '../../../../api/gameLoginTicketKey'
import rotateDialog from './component/RotateDialog.vue'

const searchFields = computed(() => [])

const {
  loading,
  tableData,
  queryParams,
  tableParams,
  onQuery,
} = useCrudTable({
  api: {
    pageApi: gameLoginTicketKeyPagePost,
  },
  immediate: true,
})

const rotateDialogRef = ref()

const onPage = usePrimeTablePage(tableParams, onQuery)

const onRotateSubmit = async (payload: {  expireTime: number | null }) => {
  const confirmed = await showConfirm('确认为该应用轮换签名密钥？新密钥立即生效，若指定到期日则旧密钥到期后自然退场。', '提示')
  if (!confirmed) {
    return false
  }
  await gameLoginTicketKeyRotatePost({expireTime: payload.expireTime})
  onQuery()
  showSuccess('签名密钥已轮换')
  return true
}

const onEnable = async (row: any) => {
  await gameLoginTicketKeyEnablePost({id: row.id})
  onQuery()
  showSuccess('已启用')
}

const onDisable = async (row: any) => {
  const confirmed = await showConfirm('禁用后该密钥无法用于签发与验签，确认禁用？', '提示')
  if (!confirmed) {
    return
  }
  await gameLoginTicketKeyDisablePost({id: row.id})
  onQuery()
  showSuccess('已禁用')
}

const columns = computed<CrudColumnConfig[]>(() => [
  {field: 'kid', header: 'Key ID', width: '240px'},
  {field: 'algorithm', header: '算法', width: '90px', align: 'center'},
  {field: 'publicKeyPem', header: '公钥 (PEM)', bodyKey: 'publicKeyPem'},
  {field: 'notBeforeTime', header: '生效时间', width: '170px', align: 'center', bodyKey: 'notBeforeTime'},
  {field: 'expireTime', header: '过期时间', width: '170px', align: 'center', bodyKey: 'expireTime'},
  {field: 'isEnabled', header: '状态', width: '90px', align: 'center', bodyKey: 'isEnabled'},
  {field: 'createdTime', header: '创建时间', width: '170px', align: 'center', bodyKey: 'createdTime'},
])

const customActions: CrudAction[] = [
  {auth: 'rotate', label: t('message.menu.catalogAction.rotate'), icon: 'fa-solid fa-rotate', onClick: (row: any) => rotateDialogRef.value?.open(row)},
  {auth: 'enable', label: t('message.menu.catalogAction.enable'), icon: 'fa-solid fa-toggle-on', severity: 'success', onClick: onEnable, visible: (row: any) => !row.isEnabled},
  {auth: 'disable', label: t('message.menu.catalogAction.disable'), icon: 'fa-solid fa-toggle-off', severity: 'warn', onClick: onDisable, visible: (row: any) => !!row.isEnabled},
]
</script>

<style scoped>
.key-pem {
  max-width: 320px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-size: 12px;
  color: var(--p-text-muted-color);
}

.key-tip {
  margin-top: 8px;
  padding: 8px 12px;
  background: var(--p-surface-100);
  border-radius: 6px;
  font-size: 12px;
  color: var(--p-text-muted-color);
}

.key-tip i {
  margin-right: 6px;
  color: var(--p-primary-color);
}
</style>
