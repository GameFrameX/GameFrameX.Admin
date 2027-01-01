<template>
  <Dialog v-model:visible="visible" modal :header="t('message.keyRing.reveal')" :style="{ width: 'min(520px, calc(100vw - 32px))' }" @hide="reveal = null">
    <div class="key-form" v-if="reveal">
      <div>
        <label class="key-label">Key ID</label>
        <div class="flex align-items-center gap-2">
          <InputText :aria-label="'Key ID'" :modelValue="reveal.kid" readonly class="w-full"/>
          <Button link :aria-label="t('message.keyRing.copy') + ' ' + 'Key ID'" @click="copyToClipboard(reveal.kid)">
            <i class="fa-solid fa-copy"></i>
          </Button>
        </div>
      </div>
      <div>
        <label class="key-label">{{ t('message.keyRing.secret') }} ({{ algorithm }})</label>
        <div class="flex align-items-center gap-2">
          <InputText :aria-label="t('message.keyRing.secret')" :modelValue="reveal.secret" readonly class="w-full"/>
          <Button link :aria-label="t('message.keyRing.copy') + ' ' + t('message.keyRing.secret')" @click="copyToClipboard(reveal.secret)">
            <i class="fa-solid fa-copy"></i>
          </Button>
        </div>
      </div>
      <div class="key-tip">
        <i class="fa-solid fa-triangle-exclamation mr-1"></i>
        {{ t('message.keyRing.save') }}
      </div>
    </div>
    <template #footer>
      <Button :label="t('message.keyRing.saved')" @click="visible = false"/>
    </template>
  </Dialog>
</template>

<script lang="ts" setup>
import { t } from '../../../../i18n'
import type { KeyReveal } from './keyRing'
import { ref } from 'vue'
import { showSuccess, showWarning } from '../../../../utils/message.ts'

defineProps<{ algorithm: string }>()
const visible = ref(false)
const reveal = ref<KeyReveal | null>(null)

const open = (data: KeyReveal) => {
  reveal.value = data
  visible.value = true
}

// 剪贴板 API 失败时降级选区复制；再失败必须如实告警——本弹窗是密钥明文唯一一次
// 展示，假「已复制」会让操作者关窗后密钥永久丢失（只能 Rotate 重建）
const fallbackCopy = (text: string) => {
  const textarea = document.createElement('textarea')
  textarea.value = text
  textarea.style.position = 'fixed'
  textarea.style.opacity = '0'
  document.body.appendChild(textarea)
  textarea.select()
  try {
    return document.execCommand('copy')
  } finally {
    textarea.remove()
  }
}

async function copyToClipboard(text?: string | null) {
  if (!text) return
  try {
    await navigator.clipboard.writeText(text)
  } catch {
    let copied = false
    try {
      copied = fallbackCopy(text)
    } catch {
      // 浏览器可能同时禁止两种复制方式。
    }
    if (!copied) {
      showWarning(t('message.keyRing.failed'))
      return
    }
  }
  showSuccess(t('message.keyRing.copied'))
}

defineExpose({ open })
</script>

<style scoped>
.key-form {
  display: flex;
  flex-direction: column;
  gap: 12px;
  padding: 4px 0 8px;
}

.key-label {
  display: block;
  margin-bottom: 6px;
  font-size: 14px;
  font-weight: 500;
}
</style>
