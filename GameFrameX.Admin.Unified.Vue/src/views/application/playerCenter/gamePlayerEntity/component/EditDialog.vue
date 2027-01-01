<template>
  <BaseEditDialog ref="dialogRef" :title="props.title" :addApi="gamePlayerAddPost" :updateApi="gamePlayerUpdatePost" :rules="rules" @reloadTable="emit('reloadTable')">
    <template #default="{ ruleForm }">
      <TextField v-model="ruleForm.description" name="description" :label="t('message.gameBusiness.description')" :placeholder="t('message.gameBusiness.pleaseEnterDescription')" maxlength="512"/>
    </template>
  </BaseEditDialog>
</template>

<script lang="ts" setup>
import {ref} from 'vue'
import BaseEditDialog from '../../../../../components/base-edit-dialog/index.vue'
import {TextField} from '../../../../../components/crud-form-fields'
import { gamePlayerAddPost, gamePlayerUpdatePost } from '../../../../../api/gamePlayer'

const props = defineProps({
  title: {type: String, default: ''},
})
const emit = defineEmits(['reloadTable'])
const dialogRef = ref()

const rules = {
}

defineExpose({
  openDialog: (row: any) => dialogRef.value?.openDialog(row),
  get isEditor() { return dialogRef.value?.isEditor },
  set isEditor(val) { if (dialogRef.value) dialogRef.value.isEditor = val },
})
</script>
