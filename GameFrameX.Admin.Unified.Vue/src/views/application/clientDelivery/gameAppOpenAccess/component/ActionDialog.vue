<template>
  <BaseActionDialog v-model:visible="visible" :title="title"
                    :confirmLabel="confirmLabel"
                    :confirmSeverity="confirmSeverity"
                    confirmIcon="fa-solid fa-triangle-exclamation"
                    :onSubmit="confirm"
                    @cancel="reset"
                    @success="reset(); emit('done')">
    <div v-if="row" class="flex flex-column gap-2">
      <div class="p-2 border-round text-sm">
        <div><span class="action-muted">{{ t('message.gameBusiness.openAccess.scenario') }}：</span>{{ row.scenario || '-' }}</div>
        <div><span class="action-muted">{{ t('message.gameBusiness.openAccess.subjectName') }}：</span>{{ row.subjectName || '-' }}</div>
        <div class="white-space-nowrap overflow-hidden text-overflow-ellipsis">
          <span class="action-muted">{{ t('message.gameBusiness.openAccess.accessKey') }}：</span>{{ row.accessKey }}
        </div>
      </div>

      <FormLabel :required="requiresReason" class="font-medium action-muted">{{ t('message.gameBusiness.openAccess.reasonLabel') }}</FormLabel>
      <Textarea v-model="reason" :rows="3" :autoResize="true" class="w-full"
                :placeholder="t('message.gameBusiness.openAccess.reasonPlaceholder')" />
      <small v-if="reasonError" class="action-error">{{ reasonError }}</small>

      <Message v-if="warningText" :severity="action === 'revoke' ? 'error' : 'warn'" :closable="false">{{ warningText }}</Message>
    </div>
  </BaseActionDialog>
</template>

<script lang="ts" setup name="gameAppOpenAccessActionDialog">
import BaseActionDialog from '../../../../../components/base-action-dialog/index.vue'
import { ref, computed } from 'vue'
import Textarea from 'primevue/textarea'
import { t } from '../../../../../i18n/index'
import { showSuccess } from '../../../../../utils/message'
import {
  gameAppOpenAccessRevokePost,
  gameAppOpenAccessEnablePost,
  gameAppOpenAccessDisablePost,
  gameAppOpenAccessRefreshPost,
} from '../../../../../api/gameAppOpenAccess'

type ActionType = 'revoke' | 'enable' | 'disable' | 'refresh'

const emit = defineEmits(['done', 'secret'])

const visible = ref(false)
const row = ref<any>(null)
const action = ref<ActionType>('revoke')
const requiresReason = computed(() => action.value === 'revoke')
const reason = ref('')
const reasonError = ref('')

const title = computed(() => {
  const map: Record<ActionType, string> = {
    revoke: t('message.gameBusiness.openAccess.revokeTitle'),
    enable: t('message.gameBusiness.openAccess.enableTitle'),
    disable: t('message.gameBusiness.openAccess.disableTitle'),
    refresh: t('message.gameBusiness.openAccess.refreshTitle'),
  }
  return map[action.value]
})

const confirmLabel = computed(() => {
  const map: Record<ActionType, string> = {
    revoke: t('message.gameBusiness.openAccess.revoke'),
    enable: t('message.gameBusiness.openAccess.enable'),
    disable: t('message.gameBusiness.openAccess.disable'),
    refresh: t('message.gameBusiness.openAccess.refresh'),
  }
  return map[action.value]
})

const confirmSeverity = computed(() => {
  if (action.value === 'revoke' || action.value === 'disable' || action.value === 'refresh') return 'danger'
  return 'success'
})

const warningText = computed(() => {
  if (action.value === 'revoke') return t('message.gameBusiness.openAccess.revokeWarning')
  if (action.value === 'refresh') return t('message.gameBusiness.openAccess.refreshWarning')
  return ''
})

const apiMap = {
  revoke: gameAppOpenAccessRevokePost,
  enable: gameAppOpenAccessEnablePost,
  disable: gameAppOpenAccessDisablePost,
  refresh: gameAppOpenAccessRefreshPost,
}

const successMessageMap: Record<ActionType, string> = {
  revoke: 'message.gameBusiness.openAccess.revokeSuccess',
  enable: 'message.gameBusiness.openAccess.enableSuccess',
  disable: 'message.gameBusiness.openAccess.disableSuccess',
  refresh: 'message.gameBusiness.openAccess.refreshSuccess',
}

const reset = () => {
  row.value = null
  reason.value = ''
  reasonError.value = ''
}

const confirm = async () => {
  const trimmed = reason.value.trim()

  // 吊销必须填写原因
  if (requiresReason.value && !trimmed) {
    reasonError.value = t('message.gameBusiness.openAccess.reasonRequired')
    return false
  }
  if (trimmed.length > 256) {
    reasonError.value = t('message.gameBusiness.openAccess.reasonTooLong')
    return false
  }

  const payload: any = {
    id: row.value.id,
    rowVersion: row.value.rowVersion,
  }
  if (trimmed) {
    payload.reason = trimmed
  }

  const res: any = await apiMap[action.value](payload)

  // 轮换成功后返回 SecretResult（一次性展示）
  if (action.value === 'refresh') {
    const secret = res?.data?.data
    if (secret) {
      emit('secret', secret)
    }
  }

  showSuccess(t(successMessageMap[action.value]))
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
