<template>
  <Dialog
    v-model:visible="visible"
    modal
    :header="t('message.gameBusiness.order.detailTitle')"
    :draggable="false"
    class="w-full md:w-44rem"
    @hide="onClose"
  >
    <div v-block-loading="loading">
      <div v-if="row" class="grid grid-cols-2" style="gap: 0.75rem 1.5rem;">
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.orderId') }}</div>
          <div class="break-all font-medium">{{ row.id }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.thirdPartyOrderId') }}</div>
          <div class="break-all font-medium">{{ row.orderId || '-' }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.orderStatus') }}</div>
          <Tag :value="getStatusDesc(row.status)" :severity="row.status === 3 ? undefined : 'danger'" />
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.moneyAmountCents') }}</div>
          <div class="font-bold">{{ row.amount }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.player.areaName') }}</div>
          <div class="break-all">{{ getAreaName(row.areaId) }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.redeemcode.playerId') }}</div>
          <div class="break-all">{{ row.playerId || '-' }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.user.userId') }}</div>
          <div class="break-all">{{ row.accountId || '-' }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.payChannel') }}</div>
          <div class="break-all">{{ row.payChannel || '-' }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.commodityProductId') }}</div>
          <div class="break-all">{{ row.productId || '-' }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.globalPlatform') }}</div>
          <div class="break-all">{{ row.platform || '-' }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.channelDefinition') }}</div>
          <div class="break-all">{{ row.channel || '-' }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.subChannel') }}</div>
          <div class="break-all">{{ row.subChannel || '-' }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.isSandboxEnv') }}</div>
          <Tag :value="row.isSandbox ? t('message.gameBusiness.yes') : t('message.gameBusiness.no')" :severity="row.isSandbox ? 'warn' : undefined" />
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.adventureSuffix') }}</div>
          <div class="break-all">{{ row.adventureSuffix || '-' }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.playerRegisterTime') }}</div>
          <div>{{ formatUnix(row.playerRegisterTime) || '-' }}</div>
        </div>
        <div>
          <div class="text-color-secondary text-sm mb-1">{{ t('common.label.createTime') }}</div>
          <div>{{ formatUnix(row.createdTime) || '-' }}</div>
        </div>
        <div style="grid-column: 1 / -1">
          <div class="text-color-secondary text-sm mb-1">{{ t('message.gameBusiness.order.orderContent') }}</div>
          <div v-if="parsedRewards.length" class="flex flex-wrap gap-1">
            <Tag v-for="(item, index) in parsedRewards" :key="index" severity="info">
              {{ item.id }} x{{ item.count }}
            </Tag>
          </div>
          <span v-else class="text-color-secondary">-</span>
        </div>
      </div>
    </div>
    <template #footer>
      <Button :label="t('message.common.button.close')" text @click="visible = false" />
    </template>
  </Dialog>
</template>

<script lang="ts" setup name="gamePlayerOrderDetailDialog">
import { ref, computed } from 'vue'
import Dialog from 'primevue/dialog'
import Button from 'primevue/button'
import Tag from 'primevue/tag'
import { gamePlayerOrderDetailGet } from '../../../../../api/gamePlayerOrder'
import { formatUnix } from '../../../../../utils/formatTime.ts'
import commonFunction from '../../../../../utils/commonFunction.ts'
import { parseRewardItems } from '../../../../../components/reward-items-editor/rewardItems.ts'

const props = withDefaults(defineProps<{
  areaList?: any[]
  statusOptions?: any[]
}>(), {
  areaList: () => [],
  statusOptions: () => [],
})

const { getEnumDesc } = commonFunction()
const visible = ref(false)
const loading = ref(false)
const row = ref<any>(null)

const parsedRewards = computed(() => {
  const content = row.value?.content
  if (!content) return []
  try {
    const parsed = typeof content === 'string' ? JSON.parse(content) : content
    return parseRewardItems((parsed as any)?.RewardsItem)
  } catch {
    return []
  }
})

const getStatusDesc = (status: number) => getEnumDesc(status, props.statusOptions)

const getAreaName = (areaId: number) => {
  for (const item of props.areaList) {
    if (item.id == areaId) {
      return item.label ? `${item.value}-${item.label}` : item.value
    }
  }
  return areaId ?? '-'
}

const onClose = () => {
  row.value = null
}

const openDialog = async (target: any) => {
  if (!target?.id) return
  row.value = null
  loading.value = true
  try {
    // 订单详情必须实时请求后端鉴权接口，拒绝跨应用或撤权后展示陈旧表格行。
    const res = await gamePlayerOrderDetailGet({ id: target.id })
    const detail = res.data?.data
    if (!detail) return
    row.value = detail
    visible.value = true
  } catch {
    visible.value = false
    row.value = null
  } finally {
    loading.value = false
  }
}

defineExpose({ openDialog })
</script>
