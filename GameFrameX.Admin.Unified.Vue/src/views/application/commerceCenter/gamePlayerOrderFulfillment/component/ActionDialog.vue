<template>
  <BaseActionDialog v-model:visible="visible" :title="title"
                    :confirmLabel="confirmLabel"
                    confirmSeverity="danger"
                    confirmIcon="fa-solid fa-triangle-exclamation"
                    :onSubmit="confirm"
                    @cancel="reset"
                    @success="reset(); emit('done')">
    <div v-if="row" class="flex flex-column gap-2">
      <div class="p-2 border-round text-sm">
        <div><span class="action-muted">{{ t('message.gameBusiness.orderFulfillment.orderId') }}：</span>{{ row.orderId }}</div>
        <div><span class="action-muted">{{ t('message.gameBusiness.orderFulfillment.amountCents') }}：</span>{{ row.amount }}</div>
        <div><span class="action-muted">{{ t('message.gameBusiness.orderFulfillment.type') }}：</span>{{ typeDesc(row.type) }}</div>
        <div><span class="action-muted">{{ t('message.gameBusiness.orderFulfillment.status') }}：</span>{{ statusDesc(row.status) }}</div>
        <div class="white-space-nowrap overflow-hidden text-overflow-ellipsis"><span class="action-muted">{{ t('message.gameBusiness.orderFulfillment.idempotencyKey') }}：</span>{{ row.idempotencyKey }}</div>
      </div>
      <FormLabel required class="font-medium action-muted">{{ t('message.gameBusiness.orderFulfillment.reasonLabel') }}</FormLabel>
      <Textarea v-model="reason" :rows="3" :autoResize="true" class="w-full"
                :placeholder="t('message.gameBusiness.orderFulfillment.reasonPlaceholder')" />
      <small v-if="reasonError" class="action-error">{{ reasonError }}</small>
      <div class="text-sm action-muted">{{ t('message.gameBusiness.orderFulfillment.actionWarning') }}</div>
    </div>
  </BaseActionDialog>
</template>

<script lang="ts" setup name="gamePlayerOrderFulfillmentActionDialog">
import BaseActionDialog from '../../../../../components/base-action-dialog/index.vue'
import { ref, computed } from 'vue'
import Textarea from 'primevue/textarea'
import { t } from '../../../../../i18n/index'
import { showSuccess } from '../../../../../utils/message'
import { gamePlayerOrderFulfillmentRefundPost, gamePlayerOrderFulfillmentCompensatePost, gamePlayerOrderFulfillmentResendPost } from '../../../../../api/gamePlayerOrderFulfillment'

import { FULFILLMENT_TYPE_OPTIONS, FULFILLMENT_STATUS_OPTIONS } from '../constants'

type ActionType = 'refund' | 'compensate' | 'resend' | 'reconcile'

const visible = ref(false)
const row = ref<any>(null)
const action = ref<ActionType>('refund')
const reason = ref('')
const reasonError = ref('')

const emit = defineEmits(['done'])

const title = computed(() => {
  const map: Record<ActionType, string> = {
    refund: t('message.gameBusiness.orderFulfillment.refundTitle'),
    compensate: t('message.gameBusiness.orderFulfillment.compensateTitle'),
    reconcile: t('message.gameBusiness.orderFulfillment.reconcile'),
    resend: t('message.gameBusiness.orderFulfillment.resendTitle'),
  }
  return map[action.value]
})

const confirmLabel = computed(() => {
  const map: Record<ActionType, string> = {
    refund: t('message.gameBusiness.orderFulfillment.refund'),
    compensate: t('message.gameBusiness.orderFulfillment.compensate'),
    reconcile: t('message.gameBusiness.orderFulfillment.reconcile'),
    resend: t('message.gameBusiness.orderFulfillment.resend'),
  }
  return map[action.value]
})

const typeDesc = (v: number) => {
  const item = FULFILLMENT_TYPE_OPTIONS.find((i) => i.value === v)
  return item ? t(`message.gameBusiness.orderFulfillment.${item.i18nKey}`) : v
}
const statusDesc = (v: number) => {
  const item = FULFILLMENT_STATUS_OPTIONS.find((i) => i.value === v)
  return item ? t(`message.gameBusiness.orderFulfillment.${item.i18nKey}`) : v
}

const apiMap = {
  refund: gamePlayerOrderFulfillmentRefundPost,
  compensate: gamePlayerOrderFulfillmentCompensatePost,
  resend: gamePlayerOrderFulfillmentResendPost,
  reconcile: gamePlayerOrderFulfillmentResendPost,
}

const reset = () => {
  row.value = null
  reason.value = ''
  reasonError.value = ''
}

const confirm = async () => {
  const trimmed = reason.value.trim()
  if (!trimmed) {
    reasonError.value = t('message.gameBusiness.orderFulfillment.reasonRequired')
    return false
  }
  if (trimmed.length > 500) {
    reasonError.value = t('message.gameBusiness.orderFulfillment.reasonTooLong')
    return false
  }
  // 核对与重发共用 resend 端点：核对显式带 reconcileOnly，后端只查回执、绝不投递。
  await apiMap[action.value]({ id: row.value.id, reason: trimmed, reconcileOnly: action.value === 'reconcile' })
  showSuccess(t('message.common.message.success'))
  return true
}

const openDialog = (act: ActionType, targetRow: any) => {
  action.value = act
  row.value = targetRow
  reason.value = ''
  reasonError.value = ''
  visible.value = true
}

defineExpose({ openDialog })
</script>
