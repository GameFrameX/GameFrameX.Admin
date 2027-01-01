<template>
  <BaseEditDialog ref="dialogRef" class="server-config-edit-dialog" :title="props.title" :addApi="gameAppServerConfigAddPost" :updateApi="gameAppServerConfigUpdatePost" :rules="rules" :beforeSubmit="beforeSubmit" scrollable @reloadTable="emit('reloadTable')">
    <template #default="{ ruleForm, isEditor }">
      <div class="server-config-edit-dialog-content">
      <TextField v-model="ruleForm.key" name="key" :label="t('message.client.serverConfigKey')" :placeholder="t('message.client.serverConfigKeyPlaceholder')" maxlength="256"/>
      <FormLabel>{{ t('message.client.serverConfigMd5') }}</FormLabel>
      <div>
        <span v-if="isEditor" :title="currentMd5" class="md5-readonly">{{ currentMd5 }}</span>
        <span v-else class="md5-readonly md5-pending">-</span>
        <div class="md5-help">{{ t('message.client.serverConfigMd5Help') }}</div>
      </div>
      <FormLabel name="config">{{ t('message.client.serverConfigContent') }}</FormLabel>
      <FormField name="config" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="config" :label="t('message.client.serverConfigContent')" kind="textarea">
          <Textarea v-bind="fProps" v-model="ruleForm.config" :placeholder="t('message.client.serverConfigContentPlaceholder')" :autoResize="true" rows="14" class="w-full code-textarea" @update:model-value="validateJson"/>
        </FieldHelp>
        <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
        <Message v-else-if="jsonError" severity="error" size="small" variant="simple">{{ jsonError }}</Message>
      </FormField>
      <FormLabel>{{ t('message.client.isEnabled') }}</FormLabel>
      <div>
        <FieldHelp name="enabled" :label="t('message.client.isEnabled')" kind="toggle">
          <ToggleSwitch v-model="ruleForm.enabled"/>
        </FieldHelp>
        <div class="md5-help">{{ t('message.client.serverConfigEnabledHelp') }}</div>
      </div>
      <TextareaField v-model="ruleForm.description" name="description" :label="t('message.client.descriptionInfo')" :placeholder="t('message.common.form.pleaseInput')" maxlength="512" :autoResize="true" rows="2"/>
      </div>
    </template>
  </BaseEditDialog>
</template>
<script lang="ts" setup>
import FieldHelp from '../../../../../components/form-help-text/FieldHelp.vue'
import {ref} from 'vue'
import FormField from '@primevue/forms/formfield'
import Message from 'primevue/message'
import Textarea from 'primevue/textarea'
import BaseEditDialog from '../../../../../components/base-edit-dialog/index.vue'
import {TextField, TextareaField} from '../../../../../components/crud-form-fields'
import {showError} from '../../../../../utils/message'
import { gameAppServerConfigAddPost, gameAppServerConfigUpdatePost } from '../../../../../api/gameAppServerConfig'

var props = defineProps({
  title: {
    type: String,
    default: '',
  },
})
const emit = defineEmits(['reloadTable'])

const dialogRef = ref()
const currentMd5 = ref('')
const jsonError = ref('')

const rules = {
  key: [{required: true, message: () => t('message.client.serverConfigKeyRequired'), trigger: 'blur'}],
  config: [{required: true, message: () => t('message.client.serverConfigContentRequired'), trigger: 'blur'}],
}

// 输入实时 JSON 预校验（提交前 beforeSubmit 兜底拦截，同 deviceWhitelistJson 先例）
const validateJson = (value: string) => {
  if (value === undefined || value === null || String(value).trim() === '') {
    jsonError.value = ''
    return
  }
  try {
    JSON.parse(String(value))
    jsonError.value = ''
  } catch (e: any) {
    jsonError.value = t('message.client.serverConfigJsonInvalid') + (e?.message ? `：${e.message}` : '')
  }
}

const openDialog = (row: any) => {
  currentMd5.value = row?.md5 ? String(row.md5) : ''
  jsonError.value = ''
  dialogRef.value.openDialog(row)
}

const beforeSubmit = (ruleForm: any) => {
  ruleForm.enabled = ruleForm.enabled !== false
  ruleForm.description = ruleForm.description ?? ''
  try {
    JSON.parse(String(ruleForm.config ?? ''))
  } catch (e: any) {
    jsonError.value = t('message.client.serverConfigJsonInvalid') + (e?.message ? `：${e.message}` : '')
    showError(jsonError.value)
    return false
  }
  return ruleForm
}

defineExpose({
  openDialog,
  get isEditor() { return dialogRef.value?.isEditor },
  set isEditor(val) { if (dialogRef.value) dialogRef.value.isEditor = val },
})
</script>

<style scoped>
.server-config-edit-dialog-content {
  display: contents;
}

.md5-readonly {
  font-family: var(--font-mono, monospace);
  word-break: break-all;
}

.md5-pending {
  color: var(--p-text-muted-color, inherit);
}

.md5-help {
  margin-top: 4px;
  color: var(--p-text-muted-color, inherit);
  font-size: 12px;
  line-height: 1.4;
}

.code-textarea {
  font-family: var(--font-mono, monospace);
  font-size: 12px;
}
</style>
