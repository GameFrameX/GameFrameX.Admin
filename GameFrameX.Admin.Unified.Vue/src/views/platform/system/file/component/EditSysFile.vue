<template>
  <BaseEditDialog
    ref="dialogRef"
    :title="props.title"
    :addApi="(params: any) => fileUpdatePost(params)"
    :updateApi="(params: any) => fileUpdatePost(params)"
    idCheckMode="system"
    @reloadTable="emits('query')"
  >
    <template #default="{ ruleForm }">
      <FormLabel>{{ t('system.file.fileName') }}</FormLabel>
      <div><FieldHelp name="fileName" :label="t('system.file.fileName')" kind="text"><InputText v-model="ruleForm.fileName" :placeholder="t('system.file.fileName')" class="w100"/></FieldHelp></div>
    </template>
  </BaseEditDialog>
</template>

<script lang="ts" setup name="systemEditFile">
import FieldHelp from '../../../../../components/form-help-text/FieldHelp.vue'

import {ref} from 'vue'
import BaseEditDialog from '../../../../../components/base-edit-dialog/index.vue'
import {fileUpdatePost} from '../../../../../api/file';

const props = defineProps({title: String, systemFileId: Number})
const emits = defineEmits(['query'])
const dialogRef = ref()

defineExpose({openDialog: (row: any) => dialogRef.value?.openDialog(row)})
</script>
