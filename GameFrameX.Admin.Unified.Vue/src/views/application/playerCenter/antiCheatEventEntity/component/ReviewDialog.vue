<template>
  <BaseActionDialog v-model:visible="visible" :title="t('message.gameBusiness.antiCheat.review.title')"
                    confirmSeverity="warn"
                    :onSubmit="submit"
                    @success="emit('reviewed')">
    <div class="antiCheat-review">
      <div class="field">
        <label>{{ t('message.gameBusiness.antiCheat.targetId') }}</label>
        <div class="readonly">{{ row.targetId }}</div>
      </div>
      <div class="field">
        <label>{{ t('message.gameBusiness.antiCheat.suggestedAction.label') }}</label>
        <div class="readonly">
          <Tag :value="suggestedLabel(row.suggestedAction)" :severity="suggestedActionSeverity(row.suggestedAction)"/>
        </div>
      </div>
      <div class="field">
        <FormLabel required>{{ t('message.gameBusiness.antiCheat.review.target') }}</FormLabel>
        <Select v-model="form.manualReviewState" :options="REVIEW_TARGET_OPTIONS" optionLabel="label" optionValue="value"
                :placeholder="t('message.gameBusiness.antiCheat.review.pleaseSelectTarget')" class="w-full" filter/>
      </div>
      <div class="field">
        <label>{{ t('message.gameBusiness.antiCheat.reviewNote') }}</label>
        <Textarea v-model="form.reviewNote" rows="3" class="w-full" :maxlength="500"/>
      </div>
    </div>
  </BaseActionDialog>
</template>

<script lang="ts" setup="" name="antiCheatReviewDialog">
import BaseActionDialog from '../../../../../components/base-action-dialog/index.vue'
import {ref} from 'vue'
import {showConfirm, showSuccess} from '../../../../../utils/message'
import { gameAntiCheatEventReviewPost } from '../../../../../api/gameAntiCheatEvent'
import {
    ANTI_CHEAT_SUGGESTED_ACTION_OPTIONS,
    REVIEW_TARGET_OPTIONS,
    suggestedActionSeverity,
} from '../constants'

const emit = defineEmits<{ (e: 'reviewed'): void }>()

const visible = ref(false)
const row = ref<any>({})
const form = ref<{ manualReviewState: number | undefined; reviewNote: string }>({manualReviewState: undefined, reviewNote: ''})

const labelOf = (options: Array<{ value: number; label: string }>, value: number): string => {
    const found = options.find((o) => o.value === value)
    return found ? t(found.label) : ''
}
const suggestedLabel = (v: number) => labelOf(ANTI_CHEAT_SUGGESTED_ACTION_OPTIONS, v)

const open = (data: any) => {
    row.value = data
    form.value = {manualReviewState: undefined, reviewNote: ''}
    visible.value = true
}

const submit = async () => {
  if (!form.value.manualReviewState) {
      return false
  }
  const confirmed = await showConfirm(
      t('message.gameBusiness.antiCheat.review.confirm'),
      t('message.common.message.tip'),
      {confirmText: t('message.common.button.confirm'), cancelText: t('message.common.button.cancel'), type: 'warning'},
  )
  if (!confirmed) {
      return false
  }
  await gameAntiCheatEventReviewPost({
      id: row.value.id,
      rowVersion: row.value.rowVersion,
      manualReviewState: form.value.manualReviewState,
      reviewNote: form.value.reviewNote?.trim() || null,
  })
  showSuccess(t('message.gameBusiness.antiCheat.review.success'))
  return true
}

defineExpose({open})
</script>

<style scoped>
.antiCheat-review .field { margin-bottom: 12px; }
.antiCheat-review .field label { display: block; margin-bottom: 4px; }
.antiCheat-review .readonly { color: var(--p-text-muted-color); }
</style>
