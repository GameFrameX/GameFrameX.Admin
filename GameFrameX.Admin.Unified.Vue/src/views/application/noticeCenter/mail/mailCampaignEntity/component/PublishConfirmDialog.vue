<template>
  <BaseActionDialog v-model:visible="visible" :title="t('message.gameBusiness.mailCampaign.publishTitle')"
                    :width="640"
                    :confirmLabel="t('message.gameBusiness.mailCampaign.publish')"
                    confirmSeverity="warn"
                    confirmIcon="fa-solid fa-paper-plane"
                    :confirmDisabled="!scopeConfirmed || previewLoading"
                    :onSubmit="confirm"
                    v-slot="{ submitting }"
                    @cancel="reset"
                    @success="reset(); emit('done')">
    <div v-if="row" class="flex flex-column gap-3">
      <div class="p-3 border-round text-sm">
        <div><span class="action-muted">{{ t('message.gameBusiness.mailCampaign.name') }}：</span>{{ row.name }}</div>
        <div><span class="action-muted">{{ t('message.gameBusiness.mailCampaign.mailType') }}：</span>{{ mailTypeDesc(row.mailType) }}</div>
        <div><span class="action-muted">{{ t('message.gameBusiness.mailCampaign.publishStatus') }}：</span>{{ statusDesc(row.publishStatus) }}</div>
        <div v-if="row.serverCampaignId && row.serverCampaignId > 0"><span class="action-muted">{{ t('message.gameBusiness.mailCampaign.serverCampaignId') }}：</span>{{ row.serverCampaignId }}</div>
      </div>
      <div class="flex align-items-center gap-2">
        <Button :label="t('message.gameBusiness.mailCampaign.refreshHitCount')" icon="fa-solid fa-bolt" severity="info" text size="small" :disabled="submitting" :loading="previewLoading" @click="loadPreview"/>
        <div v-if="hitCountText" class="text-sm font-medium">{{ hitCountText }}</div>
      </div>
      <Message severity="warn" :closable="false">{{ t('message.gameBusiness.mailCampaign.publishWarning') }}</Message>
      <CampaignScopeConfirmation v-model="scopeConfirmed" :campaign="row" />
    </div>
  </BaseActionDialog>
</template>

<script lang="ts" setup name="gameMailCampaignPublishDialog">
import CampaignScopeConfirmation from './CampaignScopeConfirmation.vue'
import BaseActionDialog from '../../../../../../components/base-action-dialog/index.vue'
import { ref } from 'vue'
import Button from 'primevue/button'
import { t } from '../../../../../../i18n/index'
import { showSuccess } from '../../../../../../utils/message'
import { gameMailCampaignPreviewPost, gameMailCampaignPublishPost } from '../../../../../../api/gameMailCampaign'
import {
  MAIL_CAMPAIGN_MAIL_TYPE_OPTIONS,
  MAIL_CAMPAIGN_PUBLISH_STATUS_OPTIONS,
} from '../constants'

const emit = defineEmits(['done'])

const visible = ref(false)
const scopeConfirmed = ref(false)
const previewLoading = ref(false)
const row = ref<any>(null)
const hitCountText = ref('')

const mailTypeDesc = (v: number) => {
  const item = MAIL_CAMPAIGN_MAIL_TYPE_OPTIONS.find((i) => i.value === v)
  return item ? t(item.labelKey) : v
}
const statusDesc = (v: number) => {
  const item = MAIL_CAMPAIGN_PUBLISH_STATUS_OPTIONS.find((i) => i.value === v)
  return item ? t(item.labelKey) : v
}

let previewVersion = 0
const loadPreview = async () => {
  if (!row.value?.id) return
  if (previewLoading.value) return
  const version = ++previewVersion
  scopeConfirmed.value = false
  hitCountText.value = ''
  previewLoading.value = true
  try {
    const res: any = await gameMailCampaignPreviewPost({ id: row.value.id })
    if (version !== previewVersion) return
    const hit = res.data?.data?.estimatedHitCount
    hitCountText.value = hit === -1 || hit === undefined
      ? t('message.gameBusiness.mailCampaign.estimatedHitCountUnknown')
      : `${t('message.gameBusiness.mailCampaign.estimatedHitCountLabel')}: ${hit}`
  } catch {
    if (version === previewVersion) hitCountText.value = t('message.gameBusiness.mailCampaign.previewFailed')
  } finally {
    if (version === previewVersion) previewLoading.value = false
  }
}

const reset = () => {
  previewVersion++
  row.value = null
  previewLoading.value = false
  hitCountText.value = ''
}

const confirm = async () => {
  if (!row.value?.id) return false
  try {
    await gameMailCampaignPublishPost({ id: row.value.id })
  } catch {
    // 发布失败也要刷新列表，让服务端记录的失败原因可见。
    emit('done')
    return false
  }
  showSuccess(t('message.gameBusiness.mailCampaign.publishSuccess'))
  return true
}

const openDialog = (target: any) => {
  scopeConfirmed.value = false
  row.value = target
  hitCountText.value = ''
  visible.value = true
  loadPreview()
}

defineExpose({ openDialog })
</script>
