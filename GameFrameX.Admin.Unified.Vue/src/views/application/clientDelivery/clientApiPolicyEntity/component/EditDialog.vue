<template>
  <BaseEditDialog
    ref="dialogRef"
    :title="props.title"
    width="min(760px, calc(100vw - 32px))"
    :addApi="clientApiPolicyAddPost"
    :updateApi="clientApiPolicyUpdatePost"
    :rules="rules"
    :beforeOpen="beforeOpen"
    :beforeSubmit="beforeSubmit"
    @reloadTable="emit('reloadTable')"
  >
    <template #default="{ ruleForm }">
      <BaseEditFieldGroup :title="t('message.client.clientApiPolicySectionScope')">

      </BaseEditFieldGroup>

      <BaseEditFieldGroup :title="t('message.client.clientApiPolicySectionToken')">
        <FormLabel name="signingKey">{{ t('message.client.clientApiPolicySigningKey') }}</FormLabel>
        <FormField name="signingKey" v-slot="{ props: fProps, invalid, error }">
          <FieldHelp name="signingKey" :label="t('message.client.clientApiPolicySigningKey')" kind="password"
                     :hint="t('message.client.clientApiPolicySigningKeyHint')">
            <Password v-bind="fProps" v-model="ruleForm.signingKey" :feedback="false" toggleMask class="w-full"/>
          </FieldHelp>
          <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
        </FormField>

        <FormLabel name="lifetimeMinutes">{{ t('message.client.clientApiPolicyLifetimeMinutes') }}</FormLabel>
        <FormField name="lifetimeMinutes" v-slot="{ props: fProps, invalid, error }">
          <FieldHelp name="lifetimeMinutes" :label="t('message.client.clientApiPolicyLifetimeMinutes')" kind="number"
                     :hint="t('message.client.clientApiPolicyLifetimeRange')">
            <InputNumber v-bind="fProps" v-model="ruleForm.lifetimeMinutes" :min="1" :max="10080" class="w-full"/>
          </FieldHelp>
          <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
        </FormField>
      </BaseEditFieldGroup>

      <BaseEditFieldGroup :title="t('message.client.clientApiPolicySectionTicket')">
        <FormLabel name="ticketExpireTime">{{ t('message.client.clientApiPolicyTicketExpireTime') }}</FormLabel>
        <FormField name="ticketExpireTime" v-slot="{ props: fProps, invalid, error }">
          <FieldHelp name="ticketExpireTime" :label="t('message.client.clientApiPolicyTicketExpireTime')" kind="datetime">
            <DatePicker
                v-bind="fProps"
                v-model="ruleForm.ticketExpireTime"
                showTime
                class="w-full"
                :placeholder="t('message.client.clientApiPolicyTicketExpireHint')"
                :minDate="minExpireDate"
                :maxDate="maxExpireDate"
            />
          </FieldHelp>
          <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
        </FormField>

        <FormLabel name="enableKeyAutoCreate">{{ t('message.client.clientApiPolicyEnableKeyAutoCreate') }}</FormLabel>
        <div>
          <FieldHelp name="enableKeyAutoCreate" :label="t('message.client.clientApiPolicyEnableKeyAutoCreate')" kind="toggle"
                     :hint="t('message.client.clientApiPolicyEnableKeyAutoCreateHint')">
            <ToggleSwitch v-model="ruleForm.enableKeyAutoCreate"/>
          </FieldHelp>
        </div>
      </BaseEditFieldGroup>

      <BaseEditFieldGroup :title="t('message.client.clientApiPolicySectionArea')">
        <FormLabel name="enableReturnHttpManager">{{ t('message.client.clientApiPolicyReturnHttpManager') }}</FormLabel>
        <div><FieldHelp name="enableReturnHttpManager" :label="t('message.client.clientApiPolicyReturnHttpManager')" kind="toggle"><ToggleSwitch v-model="ruleForm.enableReturnHttpManager"/></FieldHelp></div>
      </BaseEditFieldGroup>

      <BaseEditFieldGroup :title="t('message.client.clientApiPolicySectionOrder')">
        <FormLabel name="enableSandBoxRecharge">{{ t('message.client.clientApiPolicyEnableSandBoxRecharge') }}</FormLabel>
        <div><FieldHelp name="enableSandBoxRecharge" :label="t('message.client.clientApiPolicyEnableSandBoxRecharge')" kind="toggle"><ToggleSwitch v-model="ruleForm.enableSandBoxRecharge"/></FieldHelp></div>
      </BaseEditFieldGroup>

      <FormLabel name="remark">{{ t('message.common.label.remark') }}</FormLabel>
      <FormField name="remark" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="remark" :label="t('message.common.label.remark')" kind="textarea" maxLength="512">
          <Textarea v-bind="fProps" v-model="ruleForm.remark" rows="3" :autoResize="true" maxlength="512" :placeholder="t('message.common.label.remark')" class="w-full"/>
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
import Password from 'primevue/password'
import InputNumber from 'primevue/inputnumber'
import DatePicker from 'primevue/datepicker'
import ToggleSwitch from 'primevue/toggleswitch'
import Textarea from 'primevue/textarea'
import Message from 'primevue/message'
import BaseEditDialog from '../../../../../components/base-edit-dialog/index.vue'
import BaseEditFieldGroup from '../../../../../components/base-edit-dialog/FieldGroup.vue'
import { clientApiPolicyAddPost, clientApiPolicyUpdatePost } from '../../../../../api/clientApiPolicy'
import {showError} from '../../../../../utils/message'

const props = defineProps({
  title: {
    type: String,
    default: '',
  },
})
const emit = defineEmits(['reloadTable'])
const dialogRef = ref()

const SECRET_MASK = '******'
const maxTicketExpireSeconds = 30 * 24 * 60 * 60
const minExpireDate = new Date()
const maxExpireDate = new Date(Date.now() + maxTicketExpireSeconds * 1000)

const rules = {
  lifetimeMinutes: [{required: true, message: t('message.client.clientApiPolicyLifetimeRequired'), trigger: 'blur'}],
}

const beforeOpen = (form: any, isEditor: boolean) => {
  if (isEditor && form.signingKey) {
    // 输出恒为脱敏占位：编辑回显统一显示掩码，留空/掩码提交均表示保留原值
    form.signingKey = SECRET_MASK
  }
  if (!isEditor && !form.signingKey) {
    form.signingKey = ''
  }

  if (form.lifetimeMinutes === undefined || form.lifetimeMinutes === null) {
    form.lifetimeMinutes = 60
  }
  form.enableKeyAutoCreate = !!form.enableKeyAutoCreate
  form.enableReturnHttpManager = !!form.enableReturnHttpManager
  form.enableSandBoxRecharge = !!form.enableSandBoxRecharge
  // long(秒) -> Date 供 DatePicker 回显；0/空表示永不过期
  form.ticketExpireTime = form.ticketExpireTime ? new Date(form.ticketExpireTime * 1000) : null
  return form
}

const beforeSubmit = (form: any, isEditor: boolean) => {
  let lifetime = Number(form.lifetimeMinutes)
  if (!Number.isFinite(lifetime)) {
    lifetime = 60
  }
  lifetime = Math.min(10080, Math.max(1, Math.floor(lifetime)))

  let ticketExpireTime = 0
  if (form.ticketExpireTime) {
    const now = Math.floor(Date.now() / 1000)
    ticketExpireTime = Math.floor(new Date(form.ticketExpireTime).getTime() / 1000)
    if (ticketExpireTime <= now) {
      showError(t('message.client.clientApiPolicyTicketExpireInvalid'))
      return false
    }
    if (ticketExpireTime > now + maxTicketExpireSeconds) {
      showError(t('message.client.clientApiPolicyTicketExpireTooFar'))
      return false
    }
  }

  // 签名密钥：新增留空自动生成；编辑留空/掩码均保留原值（空白与掩码同义）
  const signingKey = isEditor && (!form.signingKey || form.signingKey === SECRET_MASK) ? '' : (form.signingKey ?? '')

  const normalized: Record<string, any> = {
    signingKey,
    lifetimeMinutes: lifetime,
    ticketExpireTime,
    enableKeyAutoCreate: !!form.enableKeyAutoCreate,
    enableReturnHttpManager: !!form.enableReturnHttpManager,
    enableSandBoxRecharge: !!form.enableSandBoxRecharge,
    remark: form.remark ?? '',
  }
  if (isEditor) {
    normalized.id = form.id
  }
  return normalized
}

defineExpose({
  openDialog: (row: any) => dialogRef.value?.openDialog({
    signingKey: '',
    lifetimeMinutes: 60,
    ticketExpireTime: null,
    enableKeyAutoCreate: false,
    enableReturnHttpManager: false,
    enableSandBoxRecharge: false,
    remark: '',
    ...row,
  }),
})
</script>
