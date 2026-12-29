<template>
  <Dialog v-model:visible="visible" modal :header="title" :closable="!submitting"
          :closeOnEscape="!submitting" :dismissableMask="false" :style="{ width: 'min(460px, calc(100vw - 32px))' }">
    <form class="flex flex-column gap-2" @submit.prevent="submit">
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
      <div class="flex justify-content-end gap-2 mt-2">
        <Button :label="t('message.common.button.cancel')" text :disabled="submitting" @click="visible = false" />
        <Button type="submit" :label="t('message.common.button.confirm')" :loading="submitting" :severity="action === 'rotate' ? 'warn' : undefined" />
      </div>
    </form>
  </Dialog>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import FieldHelp from '/@/components/form-help-text/FieldHelp.vue'
import { t } from '../../../i18n'
import { keyRings, type KeyKind, type KeyRow, type KeyReveal } from './keyRing'

type Action = 'add' | 'renew' | 'rotate'
const { kind } = defineProps<{ kind: KeyKind }>()
const emit = defineEmits<{ completed: [data?: KeyReveal] }>()
const ring = keyRings[kind]
const visible = ref(false)
const submitting = ref(false)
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
  if (submitting.value) return
  submitting.value = true
  try {
    const expireTime = seconds(expiration.value)
    let reveal: KeyReveal | undefined
    if (action.value === 'renew') {
      if (!target.value) return
      await ring.renew({ id: target.value.id, expireTime })
    } else if (action.value === 'rotate') {
      reveal = (await ring.rotate({ oldKeyExpireTime: expireTime })).data.data
    } else {
      reveal = (await ring.add({ notBeforeTime: seconds(start.value), expireTime, remark: remark.value || null })).data.data
    }
    visible.value = false
    emit('completed', reveal)
  } finally {
    submitting.value = false
  }
}

defineExpose({ open })
</script>
