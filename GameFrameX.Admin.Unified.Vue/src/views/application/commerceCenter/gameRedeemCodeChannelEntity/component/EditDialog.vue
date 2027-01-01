<template>
  <BaseEditDialog
    ref="dialogRef"
    :title="props.title"
    :addApi="(params: any) => gameRedeemCodeChannelAddPost(params)"
    :updateApi="(params: any) => gameRedeemCodeChannelUpdatePost(params)"
    :rules="rules"
    :beforeOpen="beforeOpen"
    @reloadTable="emit('reloadTable')"
  >
    <template #default="{ ruleForm }">
      <TextField v-model="ruleForm.name" name="name" :label="t('message.gameBusiness.name')" :placeholder="t('message.gameBusiness.pleaseEnterName')" maxlength="64"/>
      <TextField v-model="ruleForm.description" name="description" :label="t('message.gameBusiness.description')" :placeholder="t('message.gameBusiness.pleaseEnterDescription')" maxlength="512"/>
      <FormLabel name="playerUsageLimit">{{ t('message.gameBusiness.redeemcode.playerUsageLimit') }}</FormLabel>
      <FormField name="playerUsageLimit" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="playerUsageLimit" :label="t('message.gameBusiness.redeemcode.playerUsageLimit')" kind="number"
                   :hint="t('message.gameBusiness.redeemcode.playerUsageLimitHint')" :min="0" :max="99999999">
          <InputNumber v-bind="fProps" v-model="ruleForm.playerUsageLimit" :min="0" :max="99999999" class="w-full" :placeholder="t('message.gameBusiness.redeemcode.pleaseEnterPlayerUsageLimit')"/>
        </FieldHelp>
        <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
      </FormField>
    </template>
  </BaseEditDialog>
</template>

<script lang="ts" setup>
import FieldHelp from '../../../../../components/form-help-text/FieldHelp.vue'
import {ref} from 'vue'
import FormField from '@primevue/forms/formfield'
import Message from 'primevue/message'
import InputNumber from 'primevue/inputnumber'
import BaseEditDialog from '../../../../../components/base-edit-dialog/index.vue'
import {TextField} from '../../../../../components/crud-form-fields'
import { gameRedeemCodeChannelAddPost, gameRedeemCodeChannelUpdatePost } from '../../../../../api/gameRedeemCodeChannel'

const props = defineProps({
  title: {type: String, default: ''},
})
const emit = defineEmits(['reloadTable'])

const dialogRef = ref()

const rules = {
  name: [{required: true, message: t('message.gameBusiness.pleaseEnterName'), trigger: 'blur'}],
  description: [{required: true, message: t('message.gameBusiness.pleaseEnterDescription'), trigger: 'blur'}],
}

const beforeOpen = (form: any) => {


  // 每角色可用次数：缺省回退 0（默认值；后端未返回字段时保证新建/编辑回显一致）
  if (form.playerUsageLimit === undefined || form.playerUsageLimit === null) {
    form.playerUsageLimit = 0
  }
}

defineExpose({
  openDialog: (row: any) => dialogRef.value?.openDialog(row),
  get isEditor() { return dialogRef.value?.isEditor },
  set isEditor(val) { if (dialogRef.value) dialogRef.value.isEditor = val },
})
</script>
