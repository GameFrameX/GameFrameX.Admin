<template>
  <BaseEditDialog ref="dialogRef" :title="props.title"
    :addApi="gameBannerAnnouncementAddPost"
    :updateApi="gameBannerAnnouncementUpdatePost"
    :rules="rules" scrollable :beforeOpen="beforeOpen" :beforeSubmit="beforeSubmit" @reloadTable="emit('reloadTable')">
    <template #default="{ ruleForm }">
      <FormLabel name="areaId">{{ t('message.gameBusiness.mail.areaId') }}</FormLabel>
      <FormField name="areaId" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="areaId" :label="t('message.gameBusiness.mail.areaId')" kind="select">
          <Select v-bind="fProps" v-model="ruleForm.areaId" :options="areaIdOptions" optionLabel="value" optionValue="id" showClear filter :placeholder="t('message.gameBusiness.mail.pleaseSelectAreaId')" class="w-full"/>
        </FieldHelp>
        <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
      </FormField>
      <FormLabel name="priority">{{ t('message.gameBusiness.priority') }}</FormLabel>
      <FormField name="priority" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="priority" :label="t('message.gameBusiness.priority')" kind="number">
          <InputNumber v-bind="fProps" v-model="ruleForm.priority" :placeholder="t('message.gameBusiness.pleaseEnterPriority')" class="w-full"/>
        </FieldHelp>
        <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
      </FormField>
      <FormLabel name="startTime">{{ t('message.gameBusiness.startTime') }}</FormLabel>
      <FormField name="startTime" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="startTime" :label="t('message.gameBusiness.startTime')" kind="datetime">
          <DatePicker v-bind="fProps" v-model="ruleForm.startTime" showTime class="w-full" :placeholder="t('message.gameBusiness.startTime')"/>
        </FieldHelp>
        <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
      </FormField>
      <FormLabel>{{ t('message.gameBusiness.isActive') }}</FormLabel>
      <div><FieldHelp name="isActive" :label="t('message.gameBusiness.isActive')" kind="toggle"><ToggleSwitch v-model="ruleForm.isActive"/></FieldHelp></div>
      <FormLabel name="interval">{{ t('message.gameBusiness.bannerAnnouncement.interval') }}</FormLabel>
      <FormField name="interval" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="interval" :label="t('message.gameBusiness.bannerAnnouncement.interval')" kind="number">
          <InputNumber v-bind="fProps" v-model="ruleForm.interval" :placeholder="t('message.gameBusiness.bannerAnnouncement.pleaseEnterInterval')" class="w-full"/>
        </FieldHelp>
        <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
      </FormField>
      <FormLabel name="repeatCount">{{ t('message.gameBusiness.bannerAnnouncement.repeatCount') }}</FormLabel>
      <FormField name="repeatCount" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="repeatCount" :label="t('message.gameBusiness.bannerAnnouncement.repeatCount')" kind="number" :min="1">
          <InputNumber v-bind="fProps" v-model="ruleForm.repeatCount" :min="1" :placeholder="t('message.gameBusiness.bannerAnnouncement.pleaseEnterRepeatCount')" class="w-full"/>
        </FieldHelp>
        <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
      </FormField>
      <FormLabel name="endTime">{{ t('message.gameBusiness.endTime') }}</FormLabel>
      <FormField name="endTime" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="endTime" :label="t('message.gameBusiness.endTime')" kind="datetime">
          <DatePicker v-bind="fProps" v-model="ruleForm.endTime" showTime class="w-full" :placeholder="t('message.gameBusiness.endTime')"/>
        </FieldHelp>
        <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
      </FormField>
      <TextareaField v-model="ruleForm.content" name="content" :label="t('message.gameBusiness.announcement.content')" :placeholder="t('message.gameBusiness.announcement.pleaseEnterContent')" :autoResize="true" rows="3" maxlength="2048"/>
    </template>
  </BaseEditDialog>
</template>

<script lang="ts" setup>
import FieldHelp from '../../../../../../components/form-help-text/FieldHelp.vue'
import {ref} from 'vue'
import FormField from '@primevue/forms/formfield'
import Message from 'primevue/message'
import BaseEditDialog from '../../../../../../components/base-edit-dialog/index.vue'
import {TextareaField} from '../../../../../../components/crud-form-fields'

import { gameBannerAnnouncementAddPost, gameBannerAnnouncementUpdatePost } from '../../../../../../api/gameBannerAnnouncement'
import { gameAreaSelectStringPost } from '../../../../../../api/gameArea'
import {MAX_SELECT_SIZE} from '../../../../../../constants/pagination'

const props = defineProps({title: {type: String, default: ''}})
const emit = defineEmits(['reloadTable'])
const dialogRef = ref()

interface ListItem {
  id: number
  value: string
  label: string
}

const areaIdOptions = ref<ListItem[]>([])

const rules = {
  areaId: [{required: true, message: t('message.gameBusiness.pleaseSelectArea'), trigger: 'change'}],
  content: [{required: true, message: t('message.gameBusiness.announcement.pleaseEnterContent'), trigger: 'blur'}],
  priority: [{required: true, message: t('message.gameBusiness.pleaseEnterPriority'), trigger: 'blur'}],
  interval: [{required: true, message: t('message.gameBusiness.bannerAnnouncement.pleaseEnterInterval'), trigger: 'blur'}],
  repeatCount: [{required: true, message: t('message.gameBusiness.bannerAnnouncement.pleaseEnterRepeatCount'), trigger: 'blur'}],
}

const loadAreaList = async () => {
  areaIdOptions.value = (await gameAreaSelectStringPost({pageSize: MAX_SELECT_SIZE})).data.data ?? []
}

const beforeOpen = (form: any) => {


  loadAreaList()
  // 回显：long(秒) → Date 供 DatePicker 显示
  if (form.startTime && typeof form.startTime === 'number') {
    form.startTime = new Date(form.startTime * 1000)
  }
  if (form.endTime && typeof form.endTime === 'number') {
    form.endTime = new Date(form.endTime * 1000)
  }
}

const beforeSubmit = (form: any) => {
  const payload = {...form}
  // 提交：Date → long 秒
  if (payload.startTime) {
    payload.startTime = Math.floor(new Date(payload.startTime).getTime() / 1000)
  }
  if (payload.endTime) {
    payload.endTime = Math.floor(new Date(payload.endTime).getTime() / 1000)
  }
  return payload
}

defineExpose({
  openDialog: (row: any) => dialogRef.value?.openDialog({
    ...row,
    repeatCount: row?.repeatCount > 0 ? row.repeatCount : 1,
  }),
  get isEditor() { return dialogRef.value?.isEditor },
  set isEditor(val) { if (dialogRef.value) dialogRef.value.isEditor = val },
})
</script>
