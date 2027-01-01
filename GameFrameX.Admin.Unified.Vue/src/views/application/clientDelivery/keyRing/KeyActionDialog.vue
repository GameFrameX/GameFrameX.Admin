<template>
  <BaseActionDialog v-model:visible="visible" :title="title"
                    :width="460"
                    :confirmSeverity="action === 'rotate' ? 'warn' : undefined"
                    :onSubmit="submit"
                    v-slot="{ submit: submitForm }">
    <form class="flex flex-column gap-2" @submit.prevent="submitForm">
      <span v-if="action === 'renew'" class="font-mono">{{ target?.kid }}</span>
      <template v-if="action === 'add'">
        <label for="keyStart">{{ t('message.keyRing.start') }}</label>
        <FieldHelp name="notBeforeTime" kind="datetime" v-slot="{ descriptionId }">
          <DatePicker inputId="keyStart" v-model="start" showTime class="w-full"
                      :inputProps="{ 'aria-describedby': descriptionId }" :placeholder="t('message.keyRing.immediate')" />
        </FieldHelp>
      </template>
      <label for="keyExpiration">{{ action === 'rotate' ? t('message.keyRing.oldExpiration') : t('message.keyRing.expiration') }}</label>
      <FieldHelp name="expireTime" kind="datetime" v-slot="{ descriptionId }">
        <DatePicker inputId="keyExpiration" v-model="expiration" showTime class="w-full"
                    :inputProps="{ 'aria-describedby': descriptionId }"
                    :placeholder="action === 'rotate' ? t('message.keyRing.unchanged') : t('message.keyRing.never')" />
      </FieldHelp>
      <template v-if="action === 'add'">
        <label for="keyRemark">{{ t('message.common.label.remark') }}</label>
        <FieldHelp name="remark" kind="text" v-slot="{ descriptionId }">
          <InputText id="keyRemark" v-model="remark" class="w-full" :aria-describedby="descriptionId" />
        </FieldHelp>
      </template>
      <small>{{ hint }}</small>
      <!-- 底栏在表单外。保留原生回车提交，并走同一防重入口。 -->
      <button type="submit" hidden />
    </form>
  </BaseActionDialog>
</template>

<script setup lang="ts">
import BaseActionDialog from '../../../../components/base-action-dialog/index.vue'
import { computed, ref } from 'vue'
import FieldHelp from '../../../../components/form-help-text/FieldHelp.vue'
import { t } from '../../../../i18n'
import { keyRings, type KeyKind, type KeyRow, type KeyReveal } from './keyRing'

type Action = 'add' | 'renew' | 'rotate'
const { kind } = defineProps<{ kind: KeyKind }>()
const emit = defineEmits<{ completed: [data?: KeyReveal] }>()
const ring = keyRings[kind]
const visible = ref(false)
const action = ref<Action>('add')
const target = ref<KeyRow>()
const start = ref<Date | null>(null)
const expiration = ref<Date | null>(null)
const remark = ref('')
const title = computed(() => {
  const operation = action.value === 'add' ? t('message.common.button.add')
    : action.value === 'renew' ? t('message.menu.catalogAction.renew') : t('message.menu.catalogAction.rotate')
  const name = kind === 'session' ? t('message.menu.sessionKeyEntity') : t('message.menu.appSignatureKeyEntity')
  return operation + ' · ' + name
})
const hint = computed(() => action.value === 'add' ? t('message.keyRing.issue')
  : action.value === 'renew' ? t('message.keyRing.renew') : t('message.keyRing.overlap'))

function open(operation: Action, row?: KeyRow) {
  action.value = operation
  target.value = row
  start.value = null
  expiration.value = null
  remark.value = ''
  visible.value = true
}

function seconds(date: Date | null) {
  return date ? Math.floor(date.getTime() / 1000) : null
}

async function submit() {
  const expireTime = seconds(expiration.value)
  let reveal: KeyReveal | undefined
  if (action.value === 'renew') {
    if (!target.value) return false
    await ring.renew({ id: target.value.id, expireTime })
  } else if (action.value === 'rotate') {
    reveal = (await ring.rotate({ oldKeyExpireTime: expireTime })).data.data
  } else {
    reveal = (await ring.add({ notBeforeTime: seconds(start.value), expireTime, remark: remark.value || null })).data.data
  }
  emit('completed', reveal)
  return true
}

defineExpose({ open })
</script>
