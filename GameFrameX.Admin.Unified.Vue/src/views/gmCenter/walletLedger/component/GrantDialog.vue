<template>
  <Dialog v-model:visible="visible" modal :header="t('message.onlineCenter.walletLedger.grantDialogTitle')"
          :draggable="false" :dismissableMask="false" class="onlineWalletLedger-grant-dialog w-full md:w-40rem">
    <div class="flex flex-column gap-3">
      <div class="font-medium text-color-secondary">
        {{ t('message.onlineCenter.walletLedger.grantHint') }}
      </div>
      <div class="form-grid">
        <label>{{ t('message.onlineCenter.walletLedger.search.serverId') }}</label>
        <InputText :modelValue="effectiveServerId" disabled />
        <FormLabel required>{{ t('message.onlineCenter.walletLedger.search.playerId') }}</FormLabel>
        <InputText v-model="playerId" :placeholder="t('message.onlineCenter.walletLedger.search.pleaseEnterPlayerId')" />
        <label>{{ t('message.onlineCenter.walletLedger.businessOrderNumber') }}</label>
        <InputText v-model="businessOrderNumber"
                   :placeholder="t('message.onlineCenter.walletLedger.businessOrderNumberPlaceholder')" />
      </div>

      <div class="flex justify-content-between align-items-center">
        <FormLabel required class="font-medium">{{ t('message.onlineCenter.walletLedger.grantItems') }}</FormLabel>
        <Button :label="t('message.onlineCenter.walletLedger.addGrantItem')" icon="fa-solid fa-plus" size="small"
                outlined @click="addItem" />
      </div>
      <div v-for="(item, idx) in items" :key="idx" class="flex gap-2 align-items-end flex-wrap">
        <div class="flex-1">
          <FormLabel required :for="`grant-type-${idx}`">{{ t('message.onlineCenter.walletLedger.search.currencyOrItemType') }}</FormLabel>
          <InputText :id="`grant-type-${idx}`" v-model="item.itemOrCurrencyType" class="w-full"
                     :placeholder="t('message.onlineCenter.walletLedger.search.pleaseEnterCurrencyOrItemType')" />
        </div>
        <div class="flex-1">
          <FormLabel required :for="`grant-quantity-${idx}`">{{ t('message.onlineCenter.walletLedger.quantity') }}</FormLabel>
          <InputNumber :inputId="`grant-quantity-${idx}`" v-model="item.quantity" :placeholder="t('message.onlineCenter.walletLedger.quantity')" class="w-full" />
        </div>
        <Button icon="fa-solid fa-xmark" severity="secondary" text :disabled="items.length <= 1"
                @click="removeItem(idx)" />
      </div>

      <div>
        <FormLabel required class="font-medium text-color-secondary">
          {{ t('message.onlineCenter.walletLedger.reasonLabel') }}
        </FormLabel>
        <Textarea v-model="reason" :rows="3" :autoResize="true" class="w-full mt-1"
                  :placeholder="t('message.onlineCenter.walletLedger.reasonPlaceholder')" />
        <small v-if="reasonError" class="text-red-500">{{ reasonError }}</small>
      </div>
    </div>
    <template #footer>
      <Button :label="t('message.common.button.cancel')" text @click="close" />
      <Button :label="t('message.onlineCenter.walletLedger.grant')" icon="fa-solid fa-triangle-exclamation"
              severity="warn" :loading="loading" @click="confirm" />
    </template>
  </Dialog>
</template>

<script lang="ts" setup name="onlineWalletLedgerGrantDialog">
/**
 * 受限命令：人工发放弹层。
 * 经 Online Grant API 转发（绝不直写资产——vault .6 / 高危红线）。
 * 理由必填（≤500 字），幂等键 = businessOrderNumber（缺省时服务端生成）。
 */
import { ref } from 'vue'
import { usePageServer } from '../../components/usePageServer'
import Dialog from 'primevue/dialog'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import InputNumber from 'primevue/inputnumber'
import Textarea from 'primevue/textarea'
import { showSuccess } from '../../../../utils/message.ts'
import { onlineAssetGrantCommandGrantPost } from '../../../../api/onlineAssetGrantCommand'

const props = defineProps<{ serverId: string }>()

const { effectiveServerId, canQueryServer, beginServerRequest } = usePageServer(() => props.serverId)

const visible = ref(false)
const loading = ref(false)
const reason = ref('')
const reasonError = ref('')
const playerId = ref('')
const businessOrderNumber = ref('')
const items = ref<Array<{ itemOrCurrencyType: string; quantity: number | string }>>([
  { itemOrCurrencyType: '', quantity: '' },
])
const emit = defineEmits(['done'])

const close = () => {
  visible.value = false
  reset()
}

const reset = () => {
  reason.value = ''
  reasonError.value = ''
  playerId.value = ''
  businessOrderNumber.value = ''
  items.value = [{ itemOrCurrencyType: '', quantity: '' }]
}

const addItem = () => {
  items.value.push({ itemOrCurrencyType: '', quantity: '' })
}

const removeItem = (idx: number) => {
  if (items.value.length <= 1) {
    return
  }
  items.value.splice(idx, 1)
}

const validate = () => {
  if (!canQueryServer.value) return false
  reasonError.value = ''
  const trimmed = reason.value.trim()
  if (!trimmed) {
    reasonError.value = t('message.onlineCenter.walletLedger.reasonRequired')
    return false
  }
  if (trimmed.length > 500) {
    reasonError.value = t('message.onlineCenter.walletLedger.reasonTooLong')
    return false
  }
  if (!effectiveServerId.value || !playerId.value.trim()) {
    return false
  }
  for (const item of items.value) {
    if (!item.itemOrCurrencyType.trim()) {
      return false
    }
    if (item.quantity === '' || item.quantity === null || item.quantity === undefined) {
      return false
    }
  }
  return true
}

const confirm = async () => {
  const operation = beginServerRequest()
  if (!operation) return
  if (!validate()) {
    return
  }
  loading.value = true
  try {
    await onlineAssetGrantCommandGrantPost({
      serverId: operation.serverId,
      playerId: playerId.value.trim(),
      grantItems: items.value.map((i) => ({
        itemOrCurrencyType: i.itemOrCurrencyType.trim(),
        quantity: typeof i.quantity === 'string' ? Number(i.quantity) : i.quantity,
      })),
      reason: reason.value.trim(),
      businessOrderNumber: businessOrderNumber.value.trim() || undefined,
    })
    if (!operation.isCurrent()) return
    showSuccess(t('message.onlineCenter.walletLedger.grantSuccess'))
    emit('done')
    close()
  } catch {
    // 全局拦截器已弹错误提示
  } finally {
    if (operation.isCurrent()) loading.value = false
  }
}

defineExpose({
  openDialog: () => {
    reset()
    visible.value = true
  },
})
</script>
