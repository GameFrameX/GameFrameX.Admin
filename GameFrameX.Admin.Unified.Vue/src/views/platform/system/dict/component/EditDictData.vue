<template>
  <div class="sys-dictData-container">
    <Dialog v-model:visible="state.dialogVisible" draggable modal :style="{ width: 'min(700px, calc(100vw - 32px))' }"
            :header="props.title">
      <form @submit.prevent>
        <div class="flex flex-column gap-4">
          <div class="grid grid-cols-2" style="gap: 16px;">
            <div class="field">
              <FormLabel required>{{ t('system.dict.dictValue') }}</FormLabel>
              <FieldHelp name="value" :label="t('system.dict.dictValue')" kind="text" required>
                <InputText v-model="state.ruleForm.value" :placeholder="t('system.dict.dictValue')" class="w-full"/>
              </FieldHelp>
            </div>
            <div class="field">
              <FormLabel required>{{ t('common.label.code') }}</FormLabel>
              <FieldHelp name="code" :label="t('common.label.code')" kind="text" required>
                <InputText v-model="state.ruleForm.code" :placeholder="t('common.label.code')" class="w-full"/>
              </FieldHelp>
            </div>
          </div>
          <div class="field">
            <label>{{ t('system.dict.tagType') }}</label>
            <div class="flex gap-4 mt-1 flex-wrap">
              <div v-for="opt in tagTypeOptions" :key="opt.value" class="flex align-items-center gap-2">
                <FieldHelp name="tagType" :label="t('system.dict.tagType')" kind="choice">
                  <RadioButton v-model="state.ruleForm.tagType" :value="opt.value"/>
                </FieldHelp>
                <Tag :severity="opt.severity" :value="opt.label"/>
              </div>
            </div>
          </div>
          <div class="field">
            <label>{{ t('message.system.dict.styleSetting') }}</label>
            <FieldHelp name="styleSetting" :label="t('message.system.dict.styleSetting')" kind="text">
              <InputText v-model="state.ruleForm.styleSetting" placeholder="样式(Style)" class="w-full"/>
            </FieldHelp>
          </div>
          <div class="field">
            <label>{{ t('message.system.dict.classSetting') }}</label>
            <FieldHelp name="classSetting" :label="t('message.system.dict.classSetting')" kind="text">
              <InputText v-model="state.ruleForm.classSetting" placeholder="样式(Class)" class="w-full"/>
            </FieldHelp>
          </div>
          <div class="grid grid-cols-2" style="gap: 16px;">
            <div class="field">
              <label>{{ t('common.label.status') }}</label>
              <div class="mt-1"><FieldHelp name="isEnabled" :label="t('common.label.status')" kind="toggle"><ToggleSwitch v-model="state.ruleForm.isEnabled"/></FieldHelp></div>
            </div>
            <div class="field">
              <label>{{ t('common.label.sort') }}</label>
              <FieldHelp name="orderNo" :label="t('common.label.sort')" kind="number">
                <InputNumber v-model="state.ruleForm.orderNo" :placeholder="t('common.label.sort')" class="w-full"/>
              </FieldHelp>
            </div>
          </div>
          <div class="field">
            <label>{{ t('common.label.remark') }}</label>
            <FieldHelp name="remark" :label="t('common.label.remark')" kind="textarea">
              <Textarea v-model="state.ruleForm.remark" :placeholder="t('common.form.pleaseInput')" class="w-full"
                        :autoResize="true" rows="3"/>
            </FieldHelp>
          </div>
          <div class="field">
            <label>{{ t('system.dict.extData') }}</label>
            <FieldHelp name="extData" :label="t('system.dict.extData')" kind="textarea">
              <Textarea v-model="state.ruleForm.extData" :placeholder="t('system.dict.extData')" class="w-full"
                        :autoResize="true" rows="4"/>
            </FieldHelp>
          </div>
        </div>
      </form>
      <template #footer>
        <Button severity="secondary" @click="cancel">{{ t('common.button.cancel') }}</Button>
        <Button @click="submit">{{ t('common.button.confirm') }}</Button>
      </template>
    </Dialog>
  </div>
</template>

<script lang="ts" setup name="systemEditDictData">
import FieldHelp from '../../../../../components/form-help-text/FieldHelp.vue'

import {reactive} from 'vue';

import {globalDictionaryDataUpdatePost, globalDictionaryDataAddPost} from '../../../../../api/globalDictionaryData';
import type {UpdateDictionaryDataRequest} from '../../../../../api/globalDictionaryData/types';
import {isEnabled} from '../../../../../utils/isEnabled';

const tagTypeOptions = [
  {label: t('system.dict.themeColor'), value: 'default', severity: undefined},
  {label: 'success', value: 'success', severity: 'success'},
  {label: 'info', value: 'info', severity: 'info'},
  {label: 'warning', value: 'warning', severity: 'warn'},
  {label: 'danger', value: 'danger', severity: 'danger'},
];

const props = defineProps({
  title: String,
});
const emits = defineEmits(['query']);
const state = reactive({
  dialogVisible: false,
  ruleForm: {} as UpdateDictionaryDataRequest,
});

const openDialog = (row: UpdateDictionaryDataRequest) => {
  state.ruleForm = {...row};
  state.ruleForm.isEnabled = isEnabled(state.ruleForm);
  state.dialogVisible = true;
};

const closeDialog = () => {
  emits('query');
  state.dialogVisible = false;
};

const cancel = () => {
  state.dialogVisible = false;
};

const submit = async () => {
  if (state.ruleForm.id) {
    await globalDictionaryDataUpdatePost(state.ruleForm);
  } else {
    await globalDictionaryDataAddPost(state.ruleForm);
  }
  closeDialog();
};

defineExpose({openDialog});
</script>
