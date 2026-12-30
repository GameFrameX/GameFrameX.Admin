<template>
  <Dialog :visible="visible" modal :header="title" :draggable="false" :dismissableMask="false"
          :closable="!submitting" :closeOnEscape="!submitting"
          :style="{ width: `min(${width}px, calc(100vw - 32px))` }"
          @update:visible="!$event && cancel()">
    <div class="action-dialog-content">
      <slot :submit="submit" :submitting="submitting" />
    </div>
    <template #footer>
      <div class="action-dialog-footer">
        <Button type="button" severity="secondary" :label="t('message.common.button.cancel')"
                :disabled="submitting" @click="cancel" />
        <Button type="button" :label="confirmLabel || t('message.common.button.confirm')"
                :icon="confirmIcon" :severity="confirmSeverity" :loading="submitting"
                :disabled="submitting || confirmDisabled" @click="submit" />
      </div>
    </template>
  </Dialog>
</template>

<script setup lang="ts">
import { ref, watch } from 'vue'
import Dialog from 'primevue/dialog'
import Button, { type ButtonProps } from 'primevue/button'
import { t } from '../../i18n'

defineOptions({ name: 'BaseActionDialog' })

const visible = defineModel<boolean>('visible', { required: true })
const props = withDefaults(defineProps<{
  title: string
  width?: number
  confirmLabel?: string
  confirmIcon?: string
  confirmSeverity?: ButtonProps['severity']
  confirmDisabled?: boolean
  /** 仅明确返回 true 时关闭。校验不通过、取消复核和过期请求返回 false。 */
  onSubmit: () => Promise<boolean>
}>(), { width: 480 })
const emit = defineEmits<{ success: []; cancel: [] }>()
const submitting = ref(false)

// 外部切服或切换上下文关闭弹窗时，隔离上一次提交的返回结果。
let session = 0
watch(visible, () => {
  session++
  submitting.value = false
}, { flush: 'sync' })

function cancel() {
  if (submitting.value || !visible.value) return
  visible.value = false
  emit('cancel')
}

async function submit() {
  if (!visible.value || submitting.value || props.confirmDisabled) return
  const currentSession = session
  submitting.value = true
  try {
    if (await props.onSubmit() && currentSession === session && visible.value) {
      visible.value = false
      emit('success')
    }
  } catch {
    // 接口错误由全局拦截器提示，保留当前输入以便重试。
  } finally {
    if (currentSession === session) submitting.value = false
  }
}
</script>

<style scoped>
.action-dialog-content :deep(.action-muted) {
  color: var(--p-text-muted-color);
}
.action-dialog-content :deep(.action-error) {
  color: var(--p-button-text-danger-color, var(--p-red-500));
}
.action-dialog-footer {
  display: flex;
  flex-wrap: wrap;
  justify-content: flex-end;
  gap: 8px;
}
@media (max-width: 640px) {
  .action-dialog-footer :deep(button) {
    min-height: 44px;
  }
}
</style>
