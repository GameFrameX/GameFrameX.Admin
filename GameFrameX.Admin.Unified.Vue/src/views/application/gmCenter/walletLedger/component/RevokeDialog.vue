<template>
  <BaseActionDialog v-model:visible="visible" :title="t('message.onlineCenter.walletLedger.revokeDialogTitle')"
                    class="onlineWalletLedger-revoke-dialog"
                    :width="640"
                    :confirmLabel="t('message.onlineCenter.walletLedger.revoke')"
                    confirmSeverity="danger"
                    confirmIcon="fa-solid fa-triangle-exclamation"
                    :onSubmit="confirm"
                    @cancel="reset"
                    @success="reset(); emit('done')">
    <div class="flex flex-column gap-3">
      <div class="font-medium action-muted">
        {{ t('message.onlineCenter.walletLedger.revokeHint') }}
      </div>
      <div class="form-grid">
        <label>{{ t('message.onlineCenter.walletLedger.search.serverId') }}</label>
        <InputText :modelValue="effectiveServerId" disabled />
        <FormLabel required>{{ t('message.onlineCenter.walletLedger.search.playerId') }}</FormLabel>
        <InputText v-model="playerId" :placeholder="t('message.onlineCenter.walletLedger.search.pleaseEnterPlayerId')" />
        <FormLabel required>{{ t('message.onlineCenter.walletLedger.transactionIdLabel') }}</FormLabel>
        <InputText v-model="transactionId"
                   :placeholder="t('message.onlineCenter.walletLedger.pleaseEnterTransactionId')" />
        <label>{{ t('message.onlineCenter.walletLedger.businessOrderNumber') }}</label>
        <InputText v-model="businessOrderNumber"
                   :placeholder="t('message.onlineCenter.walletLedger.businessOrderNumberPlaceholder')" />
      </div>
      <div>
        <FormLabel required class="font-medium action-muted">
          {{ t('message.onlineCenter.walletLedger.reasonLabel') }}
        </FormLabel>
        <Textarea v-model="reason" :rows="3" :autoResize="true" class="w-full mt-1"
                  :placeholder="t('message.onlineCenter.walletLedger.reasonPlaceholder')" />
        <small v-if="reasonError" class="action-error">{{ reasonError }}</small>
      </div>
    </div>
  </BaseActionDialog>
</template>

<script lang="ts" setup name="onlineWalletLedgerRevokeDialog">
import BaseActionDialog from '../../../../../components/base-action-dialog/index.vue'
/**
 * 受限命令：撤销发放弹层。
 * 按 transactionId 定位原交易（P1-1 解释：UI 不再收 GrantItems）；
 * 理由必填（≤500 字）进审计。
 */
import { ref } from 'vue'
import { usePageServer } from '../../components/usePageServer'
import InputText from 'primevue/inputtext'
import Textarea from 'primevue/textarea'
import { showSuccess } from '../../../../../utils/message'
import { onlineAssetGrantCommandRevokePost } from '../../../../../api/onlineAssetGrantCommand'

const props = defineProps<{ serverId: string }>()

const { effectiveServerId, canQueryServer, beginServerRequest } = usePageServer(() => props.serverId)

const visible = ref(false)
const reason = ref('')
const reasonError = ref('')
const playerId = ref('')
const transactionId = ref('')
const businessOrderNumber = ref('')
const emit = defineEmits(['done'])

const reset = () => {
  reason.value = ''
  reasonError.value = ''
  playerId.value = ''
  transactionId.value = ''
  businessOrderNumber.value = ''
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
  if (!effectiveServerId.value || !playerId.value.trim() || !transactionId.value.trim()) {
    return false
  }
  return true
}

const confirm = async () => {
  const operation = beginServerRequest()
  if (!operation) return false
  if (!validate()) {
    return false
  }
  await onlineAssetGrantCommandRevokePost({
    serverId: operation.serverId,
    playerId: playerId.value.trim(),
    transactionId: transactionId.value.trim(),
    reason: reason.value.trim(),
    businessOrderNumber: businessOrderNumber.value.trim() || undefined,
  })
  if (!operation.isCurrent()) return false
  showSuccess(t('message.onlineCenter.walletLedger.revokeSuccess'))
  return true
}

defineExpose({
  openDialog: () => {
    reset()
    visible.value = true
  },
})
</script>
