<template>
  <div class="flex flex-column gap-2 text-sm scope-summary">
    <div>{{ t('message.application.selected') }}：{{ application?.name }} ({{ application?.id }})</div>
    <div>{{ t('message.gameBusiness.mailCampaign.areaId') }}：{{ campaign.areaId }}</div>
    <template v-if="application && audience">
      <div>{{ t('message.gameBusiness.mailCampaign.serverIds') }}：{{ audience.servers.join(', ') || unrestricted }}</div>
      <div>{{ t('message.gameBusiness.mailCampaign.channelIds') }}：{{ audience.channels.join(', ') || unrestricted }}</div>
      <div>{{ t('message.gameBusiness.mailCampaign.minLevel') }}：{{ campaign.minLevel || unrestricted }}</div>
      <div>{{ t('message.gameBusiness.mailCampaign.maxLevel') }}：{{ campaign.maxLevel || unrestricted }}</div>
      <div>{{ t('message.gameBusiness.mailCampaign.attachments') }}：{{ audience.attachments.length || '—' }}</div>
      <div v-for="(attachment, index) in audience.attachments" :key="index">
        {{ t('message.gameBusiness.mailCampaign.attachmentRewardType') }} {{ attachment.rewardType }} ·
        {{ t('message.gameBusiness.mailCampaign.attachmentItemId') }} {{ attachment.itemId }} ·
        {{ t('message.gameBusiness.mailCampaign.attachmentAmount') }} {{ attachment.amount }}
      </div>
      <label class="flex align-items-center gap-2">
        <Checkbox v-model="confirmed" binary />
        {{ t('message.gameBusiness.mailCampaign.confirmAudience') }}
      </label>
    </template>
    <Message v-else severity="error" :closable="false">
      {{ t(application ? 'message.gameBusiness.mailCampaign.invalidAudience' : 'message.applicationContext.prompt') }}
    </Message>
  </div>
</template>

<script setup lang="ts">
import { computed, watch } from 'vue'
import Checkbox from 'primevue/checkbox'
import Message from 'primevue/message'
import { t } from '../../../../../../i18n'
import { useApplicationStore } from '../../../../../../stores/application'
import type { GameMailCampaignResponse } from '../../../../../../api/gameMailCampaign/types'

const props = defineProps<{ campaign: GameMailCampaignResponse }>()
const confirmed = defineModel<boolean>({ required: true })
const store = useApplicationStore()
const application = computed(() => store.applications.find(item => item.id === store.selectedApplicationId))
const unrestricted = computed(() => t('message.gameBusiness.mailCampaign.unrestricted'))

// 解析失败不能把受限受众解释为不限。
const audience = computed(() => {
  try {
    const servers = JSON.parse(props.campaign.serverIdsJson || '[]')
    const channels = JSON.parse(props.campaign.channelIdsJson || '[]')
    const attachments = JSON.parse(props.campaign.attachmentsJson || '[]')
    if (![servers, channels, attachments].every(Array.isArray)) return null
    if (![...servers, ...channels].every(value => /^[1-9]\d*$/.test(String(value)))) return null
    if (!attachments.every((item: Record<string, unknown>) => item?.itemId != null && item.amount != null)) return null
    return { servers, channels, attachments }
  } catch {
    return null
  }
})

watch([application, () => props.campaign], () => { confirmed.value = false })
</script>

<style scoped>
.scope-summary {
  overflow-wrap: anywhere;
  font-variant-numeric: tabular-nums;
}
</style>
