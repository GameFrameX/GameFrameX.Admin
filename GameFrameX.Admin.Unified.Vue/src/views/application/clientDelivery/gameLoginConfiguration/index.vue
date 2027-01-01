<template>
  <Card>
    <template #content>
      <div class="flex flex-wrap align-items-center gap-2 mb-3">
        <h2 class="m-0 mr-auto">{{ t('application.loginConfiguration') }}</h2>
        <InputText v-model="search" :placeholder="t('application.loginFilter')" :aria-label="t('application.loginFilter')" />
        <Button :label="t('application.refresh')" severity="secondary" :loading="loading" @click="load" />
        <Button v-if="auth('gameLoginConfiguration:updatePolicy')" :label="t('application.loginPolicy')"
                severity="secondary" :disabled="!ready" @click="openPolicy" />
        <Button v-if="auth('gameLoginConfiguration:add')" icon="pi pi-plus" :label="t('application.loginAdd')"
                :disabled="!ready || !methods.length || !packages.length" @click="openEditor()" />
      </div>
      <Message v-if="error && !visible" severity="error">{{ error }}</Message>
      <Message v-else-if="ready && !methods.length" severity="info">{{ t('application.loginNotice') }}</Message>
      <Message v-else-if="ready && !packages.length" severity="info">{{ t('application.loginMissingPackage') }}</Message>
      <DataTable :value="rows" scrollable stripedRows :loading="loading" paginator :rows="20" :alwaysShowPaginator="false">
        <template #empty>{{ t('application.loginEmpty') }}</template>
        <Column :header="t('application.loginPackage')">
          <template #body="{ data }">{{ packageName(data.packageId) }}</template>
        </Column>
        <Column field="channel" :header="t('application.loginChannel')" />
        <Column :header="t('application.loginSettings')">
          <template #body="{ data }">{{ methodName(data.provider) }}</template>
        </Column>
        <Column :header="t('application.loginStatus')">
          <template #body="{ data }">
            <Tag v-if="blocked(data)" severity="warn" :value="t('application.loginBlocked')" />
            <Tag v-else :severity="data.enabled ? 'success' : 'secondary'" :value="data.enabled ? t('application.loginActive') : t('application.loginInactive')" />
          </template>
        </Column>
        <Column :header="t('application.actions')" bodyStyle="white-space: nowrap">
          <template #body="{ data }">
            <Button v-if="auth('gameLoginConfiguration:update')" text :label="t('application.loginEdit')" :disabled="busy" @click="openEditor(data)" />
            <Button v-if="auth('gameLoginConfiguration:delete')" text severity="danger" :label="t('application.loginRemove')" :disabled="busy" @click="remove(data)" />
          </template>
        </Column>
      </DataTable>
    </template>
  </Card>
  <Dialog v-model:visible="visible" :header="title" modal :closable="!busy" :style="{width: 'min(520px, calc(100vw - 32px))'}" @hide="fields = {}">
    <form class="flex flex-column gap-2" @submit.prevent="save" @input="error = ''" @change="error = ''">
      <template v-if="policy">
        <Message severity="info">{{ t('application.loginNotice') }}</Message>
        <label v-for="provider in providers" :key="provider.name" class="flex align-items-center gap-2">
          <Checkbox v-model="allowed" :value="provider.name" :disabled="busy" />
          {{ methodName(provider.name) }}
        </label>
        <template v-if="providers.some(item => item.supportsSharedCredentials && allowed.includes(item.name || ''))">
          <FormLabel for="shared">{{ t('application.loginSources') }}</FormLabel>
          <MultiSelect inputId="shared" v-model="shared" :options="shareable" filter display="chip" optionLabel="name" optionValue="id" />
          <small>{{ t('application.loginShared') }}</small>
        </template>
      </template>
      <template v-else>
        <FormLabel for="package" name="packageId">{{ t('application.loginPackage') }}</FormLabel>
        <Select inputId="package" v-model="packageId" :options="packages" optionLabel="name" optionValue="id" filter
                :disabled="!!original" @change="channel = selectedPackage?.channel?.toLowerCase() || ''" />
        <FormLabel for="channel" name="channel">{{ t('application.loginChannel') }}</FormLabel>
        <InputText id="channel" v-model.trim="channel" :disabled="!!original" maxlength="64" aria-describedby="channel-help" />
        <small id="channel-help">{{ t('application.loginChannelHelp') }}</small>
        <FormLabel for="method" name="provider">{{ t('application.loginSettings') }}</FormLabel>
        <Select inputId="method" v-model="method" :disabled="!!original" :options="original ? providers : methods"
                :optionLabel="provider => methodName(provider.name)" optionValue="name" filter @change="resetFields" />
        <template v-if="definition?.supportsSharedCredentials && sources.length">
          <FormLabel for="source">{{ t('application.loginSources') }}</FormLabel>
          <Select inputId="source" v-model="source" :options="sources" filter optionLabel="name" optionValue="id" showClear />
        </template>
        <template v-if="!source">
          <div v-for="field in parameters" :key="field.key" class="flex flex-column gap-2">
            <FormLabel :for="field.key" :required="!canRetain(field.sensitive)">{{ field.label }}</FormLabel>
            <Password v-if="field.sensitive" :inputId="field.key" v-model="fields[field.key]" toggleMask fluid
                      :feedback="false" autocomplete="new-password" :placeholder="canRetain(true) ? t('application.loginRetain') : ''" />
            <InputText v-else :id="field.key" v-model.trim="fields[field.key]" />
          </div>
        </template>
        <label class="flex align-items-center gap-2">
          <ToggleSwitch v-model="enabled" :disabled="!allowedMethod" />
          {{ enabled ? t('application.loginActive') : t('application.loginInactive') }}
        </label>
      </template>
      <Message v-if="error" severity="error">{{ error }}</Message>
      <div class="flex justify-content-end gap-2">
        <Button :label="t('application.cancel')" severity="secondary" :disabled="busy" @click="visible = false" />
        <Button type="submit" :label="t('application.save')" :loading="busy" />
      </div>
    </form>
  </Dialog>
</template>

<script setup lang="ts">
import {computed, ref, watch} from 'vue'
import Card from 'primevue/card'
import Button from 'primevue/button'
import Column from 'primevue/column'
import DataTable from 'primevue/datatable'
import Dialog from 'primevue/dialog'
import Message from 'primevue/message'
import Tag from 'primevue/tag'
import InputText from 'primevue/inputtext'
import Select from 'primevue/select'
import Checkbox from 'primevue/checkbox'
import MultiSelect from 'primevue/multiselect'
import Password from 'primevue/password'
import ToggleSwitch from 'primevue/toggleswitch'
import {FormLabel} from '../../../../components/form-label'
import {useRequiredFields} from '../../../../composables/useRequiredFields'
import {auth} from '../../../../utils/authFunction'
import {showConfirm, showSuccess} from '../../../../utils/message'
import {useApplicationStore} from '../../../../stores/application'
import {
  gameLoginConfigurationListPost, gameLoginConfigurationAddPost, gameLoginConfigurationUpdatePost,
  gameLoginConfigurationDeletePost, gameLoginConfigurationUpdatePolicyPost,
} from '../../../../api/gameLoginConfiguration'
import type {GameLoginConfigurationItemResponse, GameLoginConfigurationListResponse} from '../../../../api/gameLoginConfiguration/types'

defineOptions({name: 'gameLoginConfiguration'})
useRequiredFields({packageId: {required: true}, channel: {required: true}, provider: {required: true}})
const store = useApplicationStore()
const data = ref<GameLoginConfigurationListResponse>()
const loading = ref(false)
const busy = ref(false)
const visible = ref(false)
const policy = ref(false)
const search = ref('')
const error = ref('')
const allowed = ref<string[]>([])
const shared = ref<string[]>([])
const packageId = ref('')
const channel = ref('')
const method = ref('')
const enabled = ref(true)
const source = ref<string | null>(null)
const fields = ref<Record<string, string>>({})
const original = ref<GameLoginConfigurationItemResponse>()
const ready = computed(() => !!data.value && !loading.value && !busy.value)
const packages = computed(() => data.value?.packages ?? [])
const providers = computed(() => data.value?.providers ?? [])
const methods = computed(() => providers.value.filter(item => data.value?.loginProviders?.includes(item.name || '')))
const allowedMethod = computed(() => methods.value.some(item => item.name === method.value))
const definition = computed(() => providers.value.find(item => item.name === method.value))
const parameters = computed(() => (definition.value?.fields ?? []).map(field => ({...field, key: field.key || ''})))
const selectedPackage = computed(() => packages.value.find(item => item.id === packageId.value))
const title = computed(() => policy.value ? t('application.loginPolicy') : original.value ? t('application.loginEdit') : t('application.loginAdd'))
const packageName = (id?: string) => packages.value.find(item => item.id === id)?.name || id || ''
function methodName(name?: string | null) {
  const key = 'application.' + name
  const label = t(key)
  return label === key ? name || '' : label
}
const shareable = computed(() => packages.value.filter(item => item.hasPaymentCredentials || shared.value.includes(item.id || '')))
const sources = computed(() => {
  const options = (data.value?.weChatLoginSources ?? []).map(id => ({id, name: packageName(id)}))
  const previous = original.value?.sourcePackageId
  if (previous && previous !== '0' && !options.some(item => item.id === previous)) {
    options.push({id: previous, name: packageName(previous) + ' · ' + t('application.loginBlocked')})
  }
  if (original.value?.sourcePackageId === '0') options.unshift({id: '0', name: t('application.loginLocal')})
  return options
})
const rows = computed(() => (data.value?.items ?? []).filter(row =>
  (packageName(row.packageId) + ' ' + row.channel).toLowerCase().includes(search.value.trim().toLowerCase())))
const blocked = (row: GameLoginConfigurationItemResponse) => !data.value?.loginProviders?.includes(row.provider || '') ||
  (row.sourcePackageId && row.sourcePackageId !== '0' && !data.value?.weChatLoginSources?.includes(row.sourcePackageId))
const canRetain = (sensitive?: boolean) => sensitive && !!original.value && !original.value.sourcePackageId &&
  parameters.value.every(field => field.sensitive || fields.value[field.key] === original.value?.fields?.[field.key])

let generation = 0
async function load() {
  const current = ++generation
  visible.value = false
  error.value = ''
  data.value = undefined
  loading.value = true
  try {
    if (!store.selectedApplicationId) return
    const response = await gameLoginConfigurationListPost()
    if (generation === current) data.value = response.data.data
  } catch {
    if (generation === current) error.value = t('application.loadFailed')
  } finally {
    if (generation === current) loading.value = false
  }
}
watch(() => store.revision, load, {immediate: true})

function openPolicy() {
  allowed.value = [...(data.value?.loginProviders ?? [])]
  shared.value = [...(data.value?.weChatLoginSources ?? [])]
  policy.value = true
  error.value = ''
  visible.value = true
}
function resetFields() {
  error.value = ''
  fields.value = {}
  source.value = null
}
function openEditor(row?: GameLoginConfigurationItemResponse) {
  policy.value = false
  error.value = ''
  original.value = row
  packageId.value = row?.packageId || ''
  channel.value = row?.channel || ''
  method.value = row?.provider || ''
  enabled.value = row && blocked(row) ? false : row?.enabled ?? true
  source.value = row?.sourcePackageId ?? null
  fields.value = {...row?.fields}
  visible.value = true
}

async function mutate(action: () => Promise<unknown>, impact?: string) {
  if (busy.value) return
  const current = generation
  busy.value = true
  error.value = ''
  try {
    if (impact && !await showConfirm(t('application.loginImpact', {target: impact}), t('application.loginConfiguration'), {type: 'danger'})) return
    if (current !== generation) return
    await action()
    if (current !== generation) return
    showSuccess(t('application.loginSaved'))
    await load()
  } catch {
    if (current === generation) error.value = t('application.saveFailed')
  } finally {
    busy.value = false
  }
}
function remove(row: GameLoginConfigurationItemResponse) {
  const input = {applicationId: store.selectedApplicationId, packageId: row.packageId, channel: row.channel, provider: row.provider,
    revision: packages.value.find(item => item.id === row.packageId)?.revision}
  return mutate(() => gameLoginConfigurationDeletePost(input), [packageName(row.packageId), row.channel, methodName(row.provider)].join(' / '))
}
function save() {
  const applicationId = store.selectedApplicationId
  if (policy.value) {
    const previousLoginProviders = data.value?.loginProviders ?? []
    const previousWeChatLoginSources = data.value?.weChatLoginSources ?? []
    const removing = previousLoginProviders.some(name => !allowed.value.includes(name)) || previousWeChatLoginSources.some(id => !shared.value.includes(id))
    return mutate(() => gameLoginConfigurationUpdatePolicyPost({applicationId, previousLoginProviders, previousWeChatLoginSources,
      loginProviders: allowed.value, weChatLoginSources: shared.value}), removing ? t('application.loginPolicy') : undefined)
  }
  if (!selectedPackage.value || !/^[a-z0-9_-]{1,64}$/.test(channel.value) || !definition.value ||
      (!source.value && parameters.value.some(field => !canRetain(field.sensitive) && !fields.value[field.key]?.trim()))) {
    error.value = t('application.loginInvalid')
    return
  }
  const input = {applicationId, packageId: packageId.value, channel: channel.value, provider: method.value,
    revision: selectedPackage.value.revision, enabled: enabled.value, sourcePackageId: source.value, fields: source.value ? {} : {...fields.value}}
  const changedCredentials = original.value && ((original.value.sourcePackageId ?? null) !== source.value ||
    parameters.value.some(field => fields.value[field.key] !== original.value?.fields?.[field.key]))
  const action = original.value ? gameLoginConfigurationUpdatePost : gameLoginConfigurationAddPost
  return mutate(() => action(input), original.value?.enabled && (!enabled.value || changedCredentials) ? [packageName(packageId.value), channel.value, methodName(method.value)].join(' / ') : undefined)
}
</script>
