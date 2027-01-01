<template>
  <BaseEditDialog
    ref="dialogRef"
    :title="props.title"
    scrollable
    :addApi="gameAppPackageAddPost"
    :updateApi="gameAppPackageUpdatePost"
    :rules="rules"
    :defaultForm="defaultForm"
    :beforeOpen="beforeOpen"
    :beforeSubmit="beforeSubmit"
    @reloadTable="emit('reloadTable')"
  >
    <template #default="{ ruleForm, isEditor }">

      <FormLabel>{{ t('gameBusiness.package.parentPackage') }}</FormLabel>
      <div>
        <FieldHelp name="parentPackageId" :label="t('gameBusiness.package.parentPackage')" kind="select">
          <Select filter v-model="ruleForm.parentPackageId" :options="parentPackageOptions()" optionLabel="label" optionValue="id" :placeholder="t('gameBusiness.package.parentPackagePlaceholder')" showClear class="w-full"/>
        </FieldHelp>
        <Message severity="secondary" size="small" variant="simple" style="margin-top: 4px">{{ t('gameBusiness.package.parentPackageHint') }}</Message>
      </div>

      <TextField v-model="ruleForm.packageName" name="packageName" :label="t('gameBusiness.package.packageName')" :placeholder="t('gameBusiness.package.packageName')" maxlength="256" :disabled="isEditor"/>

      <FormLabel name="platformCode">{{ t('gameBusiness.package.platform') }}</FormLabel>
      <FormField name="platformCode" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="platformCode" :label="t('gameBusiness.package.platform')" kind="select">
          <Select filter v-bind="fProps" v-model="ruleForm.platformCode" :options="platformOptions" optionLabel="value" optionValue="value" :disabled="isEditor" class="w-full"/>
        </FieldHelp>
        <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
      </FormField>

      <FormLabel name="channelId">{{ t('gameBusiness.package.channel') }}</FormLabel>
      <FormField name="channelId" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="channelId" :label="t('gameBusiness.package.channel')" kind="select">
          <Select filter v-bind="fProps" v-model="ruleForm.channelId" :options="channelOptions" optionLabel="label" optionValue="value" :disabled="isEditor" class="w-full"/>
        </FieldHelp>
        <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
      </FormField>

      <TextField v-model="ruleForm.name" name="name" :label="t('gameBusiness.package.name')" :placeholder="t('gameBusiness.package.name')" maxlength="128"/>

      <TextField v-model="ruleForm.packageVersion" name="packageVersion" :label="t('gameBusiness.package.packageVersion')" :placeholder="t('gameBusiness.package.packageVersion')" maxlength="64"/>

      <template v-if="!ruleForm.parentPackageId">
        <FormLabel>{{ t('gameBusiness.package.masterPackage') }}</FormLabel>
        <ToggleSwitch v-model="ruleForm.packageKind" :trueValue="2" :falseValue="1" :aria-label="t('gameBusiness.package.masterPackage')" />
      </template>
      <FormLabel>{{ t('gameBusiness.package.paymentMode') }}</FormLabel>
      <Select v-model="ruleForm.platformInheritanceMode" :aria-label="t('gameBusiness.package.paymentMode')"
              :options="paymentModes(ruleForm.parentPackageId)" optionLabel="label" optionValue="value" class="w-full" />
      <template v-if="isEditor && ruleForm.parentPackageId && ruleForm.platformInheritanceMode === 1">
        <FormLabel>移除自有配置</FormLabel>
        <label class="flex align-items-center gap-2">
          <Checkbox binary v-model="ruleForm.retireOwnPaymentConfigs" />
          改为继承并删除自有支付配置
        </label>
      </template>
      <FormLabel>{{ t('application.loginSettings') }}</FormLabel>
      <div class="flex flex-column gap-2">
        <Message v-if="!enabled.length" severity="secondary" size="small">{{ t('application.loginEmpty') }}</Message>
        <Select v-model="loginChannel" editable filter :options="loginChannels" :aria-label="t('application.loginChannel')"
                :placeholder="t('application.loginChannel')" class="w-full" />
        <small>{{ t('application.loginChannelHelp') }}</small>
        <div class="flex flex-wrap gap-3">
          <label v-for="provider in available" :key="provider" class="flex align-items-center gap-2">
            <Checkbox v-model="grants" :value="loginChannel + ':' + provider"
                      :disabled="!validChannel || (!enabled.includes(provider) && !grants.includes(loginChannel + ':' + provider))" />
            {{ t('application.' + provider) }}
          </label>
        </div>
        <div class="flex flex-wrap gap-1">
          <Tag v-for="grant in grants" :key="grant" :severity="enabled.includes(grant.split(':')[1]) ? 'info' : 'secondary'"
               :value="grant.split(':')[0] + ' · ' + t('application.' + grant.split(':')[1])" />
        </div>
      </div>
      <template v-if="grants.some(isWeChatGrant)">
        <FormLabel>{{ t('application.loginSources') }}</FormLabel>
        <div class="flex flex-column gap-2">
          <Select v-model="ruleForm.weChatLoginSourceId" filter showClear :options="sources" optionLabel="label" optionValue="id"
                  :aria-label="t('application.loginSources')" class="w-full" />
          <small>{{ t('application.loginSourceHelp') }}</small>
        </div>
      </template>
      <FormLabel>{{ t('application.loginArea') }}</FormLabel>
      <Select v-model="ruleForm.loginAreaId" filter showClear :options="areas" optionLabel="label" optionValue="id"
              :aria-label="t('application.loginArea')" class="w-full" />

      <FormLabel>{{ t('gameBusiness.package.isDefault') }}</FormLabel>
      <div><FieldHelp name="isDefault" :label="t('gameBusiness.package.isDefault')" kind="toggle"><ToggleSwitch v-model="ruleForm.isDefault"/></FieldHelp></div>

      <TextField v-model="ruleForm.remark" name="remark" :label="t('gameBusiness.app.remark')" :placeholder="t('gameBusiness.app.remark')" maxlength="512"/>
    </template>
  </BaseEditDialog>
</template>

<script lang="ts" setup>
import FieldHelp from '/@/components/form-help-text/FieldHelp.vue'
import {computed, ref} from 'vue'
import { applicationMyListPost } from '/@/api/application'
import { useApplicationStore } from '/@/stores/application'
import { gameAreaSelectStringPost } from '/@/api/gameArea'
import Tag from 'primevue/tag'
import FormField from '@primevue/forms/formfield'
import Message from 'primevue/message'
import BaseEditDialog from '/@/components/base-edit-dialog/index.vue'
import {TextField} from '../../../../components/crud-form-fields'
import {showConfirm} from '../../../../utils/message'
import { gameAppPackageAddPost, gameAppPackageUpdatePost, gameAppPackagePagePost } from '../../../../api/gameAppPackage'
import { globalPlatformSelectPost } from '../../../../api/globalPlatform'
import { channelDefinitionAvailableGet } from '../../../../api/channelDefinition'
import { MAX_PAGE_SIZE, MAX_SELECT_SIZE } from '../../../../constants/pagination.ts'

import { mapAvailableChannelDefinitions } from '../../../../utils/channelDefinition.ts'

const props = defineProps({
  title: { type: String, default: '' },
})
const emit = defineEmits(['reloadTable'])
const dialogRef = ref()
const platformOptions = ref<any[]>([])
const channelOptions = ref<any[]>([])
const allPackages = ref<any[]>([])
const editingId = ref<number | undefined>(undefined)

const store = useApplicationStore()
const available = ref<string[]>([])
const enabled = ref<string[]>([])
const grants = ref<string[]>([])
const isWeChatGrant = (grant: string) => grant.endsWith(':wechatminigame')
const sources = ref<{id: string, label: string}[]>([])
const loginChannel = ref('')
const validChannel = computed(() => /^[a-z0-9_-]{1,64}$/.test(loginChannel.value))
const loginChannels = computed(() => [...new Set([
  ...(enabled.value.includes('wechatminigame') ? ['wechatminigame'] : []),
  ...channelOptions.value.map(item => item.code?.toLowerCase() as string).filter(code => code && /^[a-z0-9_-]{1,64}$/.test(code)),
  ...grants.value.map(grant => grant.split(':')[0]),
])])
const areas = ref<{id?: string | null, label?: string | null}[]>([])
let targetApplication = ''

const rules = {
  name: [{ required: true, message: t('gameBusiness.package.nameRequired'), trigger: 'blur' }],
  packageName: [{ required: true, message: t('gameBusiness.package.packageNameRequired'), trigger: 'blur' }],
  platformCode: [{ required: true, message: t('gameBusiness.package.platformRequired'), trigger: 'change' }],
  channelId: [{ required: true, message: t('gameBusiness.package.channelRequired'), trigger: 'change' }],
}

const paymentModes = (parentId?: string) => [
  {value: 2, label: t('gameBusiness.package.paymentOwn')},
  ...(parentId ? [{value: 1, label: t('gameBusiness.package.paymentInherit')}] : []),
  {value: 3, label: t('gameBusiness.package.paymentOff')},
]

const defaultForm = () => ({
  parentPackageId: undefined,
  packageKind: 1,
  platformInheritanceMode: 2,
  isDefault: false,
})

const firstOptionValue = (options: any[], ...keys: string[]) => {
  const first = options[0]
  if (!first) {
    return undefined
  }
  for (const key of keys) {
    if (first[key] !== undefined && first[key] !== null && first[key] !== '') {
      return first[key]
    }
  }
  return undefined
}

const beforeOpen = (form: any, isEditor: boolean) => {


  grants.value = form.loginGrants ? form.loginGrants.split(',') : []
  loginChannel.value = grants.value[0]?.split(':')[0] ?? form.channelCode?.toLowerCase() ?? loginChannels.value[0] ?? ''
  if (form.weChatLoginSourceId === '0') form.weChatLoginSourceId = null
  if (form.weChatLoginSourceId && !sources.value.some(source => source.id === form.weChatLoginSourceId)) {
    sources.value.push({id: form.weChatLoginSourceId, label: form.weChatLoginSourceId})
  }
  if (form.loginAreaId === '0') form.loginAreaId = null
  if (isEditor) {
    return
  }
  form.platformCode = form.platformCode ?? firstOptionValue(platformOptions.value, 'value', 'code')
  form.channelId = form.channelId ?? firstOptionValue(channelOptions.value, 'value', 'id')
}

const parentPackageOptions = () => {

  return allPackages.value
    .filter((p) => !p.parentPackageId && p.isEnabled !== false && p.id !== editingId.value)
    .map((p) => ({
      id: p.id,
      label: p.packageVersion ? `${p.packageName} / ${p.packageVersion}` : p.packageName,
    }))
}

const loadOptions = async () => {
  const id = store.selectedApplicationId
  const [platforms, channels, packages, applications, servers] = await Promise.all([
    globalPlatformSelectPost({ page: 1, pageSize: MAX_SELECT_SIZE }),
    channelDefinitionAvailableGet({pageSize: MAX_SELECT_SIZE}),
    gameAppPackagePagePost({ page: 1, pageSize: MAX_PAGE_SIZE }),
    applicationMyListPost(),
    gameAreaSelectStringPost({pageSize: MAX_SELECT_SIZE}),
  ])
  if (id !== store.selectedApplicationId) return false
  targetApplication = id
  const result = applications.data.data
  available.value = result?.availableLoginProviders ?? []
  const application = result?.items?.find(item => String(item.id) === id)
  enabled.value = application?.loginProviders ?? []
  areas.value = servers.data.data ?? []
  platformOptions.value = platforms.data.data || []
  channelOptions.value = mapAvailableChannelDefinitions(channels.data.data || [], 'id')
  const packageResult = packages.data.data || []
  allPackages.value = packageResult.items || packageResult.Items || (Array.isArray(packageResult) ? packageResult : [])
  sources.value = (application?.weChatLoginSources ?? []).map(id => {
    const name = allPackages.value.find(item => String(item.id) === id)?.name
    return { id, label: name ? name + ' · ' + id : id }
  })
}

const beforeSubmit = async (form: any, isEditor: boolean) => {
  if (!targetApplication || targetApplication !== store.selectedApplicationId) return false
  form.loginGrants = grants.value.join(',')
  form.loginAreaId = form.loginAreaId || '0'
  form.weChatLoginSourceId = grants.value.some(isWeChatGrant) ? form.weChatLoginSourceId || '0' : '0'
  if (!form.parentPackageId && form.packageKind === 3) form.packageKind = 1
  if (!form.parentPackageId && form.platformInheritanceMode === 1) form.platformInheritanceMode = 2
  if (!isEditor || form.platformInheritanceMode !== 1) delete form.retireOwnPaymentConfigs
  if (form.retireOwnPaymentConfigs && !await showConfirm(
    `将删除分包 ${form.packageName} 全部渠道、全部环境的自有支付配置并改为继承。确认继续？`,
    '确认删除自有支付配置', {type: 'danger'})) return false
  form.platformName = form.platformCode
  form.parentPackageId = form.parentPackageId || null
  return form
}

defineExpose({
  openDialog: async (row: any) => {
    if (await loadOptions() === false) return
    editingId.value = row?.id
    dialogRef.value?.openDialog(row)
  },
  get isEditor() { return dialogRef.value?.isEditor },
  set isEditor(val) { if (dialogRef.value) dialogRef.value.isEditor = val },
})
</script>
