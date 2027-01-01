<template>
  <BaseActionDialog v-model:visible="visible" title="轮换签名密钥" :width="420"
                    confirmLabel="确认轮换" confirmSeverity="warn" :onSubmit="confirm">
    <div class="rotate-form">
      <div class="rotate-label">新密钥到期时间</div>
      <DatePicker v-model="expireTime" showTime class="w-full" placeholder="留空表示永不过期"/>
      <small class="rotate-tip">留空表示永不过期；有值则新密钥在该时刻失效，旧密钥到期后自然退场。</small>
    </div>
  </BaseActionDialog>
</template>

<script lang="ts" setup>
import {ref} from 'vue'
import BaseActionDialog from '../../../../../components/base-action-dialog/index.vue'
import DatePicker from 'primevue/datepicker'

const props = defineProps<{ onRotate: (payload: { expireTime: number | null }) => Promise<boolean> }>()

const visible = ref(false)
const expireTime = ref<any>(null)

const open = () => {

  expireTime.value = null
  visible.value = true
}

const confirm = () => {
  // 到期时间存为 Unix 秒（long）；留空 = null（永不过期）
  const expireTimeLong = expireTime.value ? Math.floor(new Date(expireTime.value).getTime() / 1000) : null
  return props.onRotate({expireTime: expireTimeLong})
}

defineExpose({open})
</script>

<style scoped>
.rotate-form {
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding: 4px 0 12px;
}

.rotate-label {
  font-size: 14px;
  font-weight: 500;
}

.rotate-tip {
  color: var(--p-text-muted-color);
  font-size: 12px;
}
</style>
