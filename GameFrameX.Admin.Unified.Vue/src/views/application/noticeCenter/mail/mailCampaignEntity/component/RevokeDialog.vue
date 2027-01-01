<template>
  <BaseActionDialog v-model:visible="visible" :title="t('message.gameBusiness.mailCampaign.revokeTitle')"
                    :width="640"
                    :confirmLabel="t('message.gameBusiness.mailCampaign.revoke')"
                    confirmSeverity="warn"
                    confirmIcon="fa-solid fa-rotate-left"
                    :confirmDisabled="!scopeConfirmed"
                    :onSubmit="confirm"
                    @cancel="reset"
                    @success="reset(); emit('done')">
    <div v-if="row" class="flex flex-column gap-3">
      <div class="p-3 border-round text-sm">
        <div><span class="action-muted">{{ t('message.gameBusiness.mailCampaign.name') }}：</span>{{ row.name }}</div>
        <div><span class="action-muted">{{ t('message.gameBusiness.mailCampaign.publishStatus') }}：</span>{{ statusDesc(row.publishStatus) }}</div>
        <div><span class="action-muted">{{ t('message.gameBusiness.mailCampaign.publishedTime') }}：</span>{{ formatUnix(row.publishedTime) }}</div>
        <div v-if="row.publishVersion && row.publishVersion > 0"><span class="action-muted">{{ t('message.gameBusiness.mailCampaign.publishVersion') }}：</span>{{ row.publishVersion }}</div>
      </div>
      <Message severity="warn" :closable="false">{{ t('message.gameBusiness.mailCampaign.revokeWarning') }}</Message>
      <CampaignScopeConfirmation v-model="scopeConfirmed" :campaign="row" />
    </div>
  </BaseActionDialog>
</template>

<script lang="ts" setup name="gameMailCampaignRevokeDialog">
import CampaignScopeConfirmation from './CampaignScopeConfirmation.vue'
import BaseActionDialog from '../../../../../../components/base-action-dialog/index.vue'
import { ref } from 'vue'
import { t } from '../../../../../../i18n/index'
import { showSuccess } from '../../../../../../utils/message'
import { gameMailCampaignRevokePost } from '../../../../../../api/gameMailCampaign'
import {
  MAIL_CAMPAIGN_PUBLISH_STATUS_OPTIONS,
} from '../constants'

const emit = defineEmits(['done'])

const visible = ref(false)
const scopeConfirmed = ref(false)
const row = ref<any>(null)

const statusDesc = (v: number) => {
  const item = MAIL_CAMPAIGN_PUBLISH_STATUS_OPTIONS.find((i) => i.value === v)
  return item ? t(item.labelKey) : v
}

const formatUnix = (v?: number) => {
  if (!v || v <= 0) return '-'
  const d = new Date(v * 1000)
  return Number.isNaN(d.getTime()) ? '-' : d.toLocaleString()
}

const reset = () => {
  row.value = null
}

const confirm = async () => {
  if (!row.value?.id) return false
  await gameMailCampaignRevokePost({ id: row.value.id })
  showSuccess(t('message.gameBusiness.mailCampaign.revokeSuccess'))
  return true
}

const openDialog = (target: any) => {
  scopeConfirmed.value = false
  row.value = target
  visible.value = true
}

defineExpose({ openDialog })
</script>
