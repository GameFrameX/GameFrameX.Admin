<template>
  <BaseEditDialog ref="dialogRef" :title="props.title" :addApi="gameGoodsAddPost" :updateApi="gameGoodsUpdatePost" :rules="rules" :beforeOpen="beforeOpen" @reloadTable="emit('reloadTable')">
    <template #default="{ ruleForm }">
      <FormLabel name="configId">{{ t('message.gameBusiness.goods.configId') }}</FormLabel>
      <FormField name="configId" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="configId" :label="t('message.gameBusiness.goods.configId')" kind="number">
          <InputNumber v-bind="fProps" v-model="ruleForm.configId" :placeholder="t('message.gameBusiness.goods.pleaseEnterConfigId')" class="w-full"/>
        </FieldHelp>
        <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
      </FormField>
      <FormLabel name="classifyId">{{ t('message.gameBusiness.commodity.category') }}</FormLabel>
      <FormField name="classifyId" v-slot="{ props: fProps, invalid, error }">
        <FieldHelp name="classifyId" :label="t('message.gameBusiness.commodity.category')" kind="select">
          <Select v-bind="fProps" v-model="ruleForm.classifyId" showClear filter :options="filteredClassifyIdOptions" optionLabel="label" optionValue="value" :placeholder="t('message.gameBusiness.goods.pleaseSelectClassify')" class="w-full"/>
        </FieldHelp>
        <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
      </FormField>
      <TextField v-model="ruleForm.name" name="name" :label="t('message.gameBusiness.name')" :placeholder="t('message.gameBusiness.pleaseEnterName')" maxlength="64"/>
      <TextField v-model="ruleForm.description" name="description" :label="t('message.gameBusiness.description')" :placeholder="t('message.gameBusiness.pleaseEnterDescription')" maxlength="512"/>
    </template>
  </BaseEditDialog>
</template>

<script lang="ts" setup>
import FieldHelp from '../../../../../components/form-help-text/FieldHelp.vue'
import {ref, computed} from 'vue'
import FormField from '@primevue/forms/formfield'
import Message from 'primevue/message'
import BaseEditDialog from '../../../../../components/base-edit-dialog/index.vue'
import {TextField} from '../../../../../components/crud-form-fields'
import { gameGoodsAddPost, gameGoodsUpdatePost } from '../../../../../api/gameGoods'
import { gameGoodsCatalogueSelectPost } from '../../../../../api/gameGoodsCatalogue'

import {MAX_SELECT_SIZE} from '../../../../../constants/pagination'

const props = defineProps({
  title: {type: String, default: ''},
})
const emit = defineEmits(['reloadTable'])
const dialogRef = ref()

const rules = {
  configId: [{required: true, message: t('message.gameBusiness.goods.pleaseEnterConfigId'), trigger: 'blur'}],
  name: [{required: true, message: t('message.gameBusiness.pleaseEnterName'), trigger: 'blur'}],
}

const gameGoodsCatalogueEntityClassifyIdDropdownList = ref<any>([])
const filteredClassifyIdList = ref<any>([])

const filteredClassifyIdOptions = computed(() =>
  filteredClassifyIdList.value.map((item: any) => ({
    label: `${item.value} - ${item.label}`,
    value: item.id
  }))
)

const getGameGoodsCatalogueEntityClassifyIdDropdownList = async () => {
  let list = await gameGoodsCatalogueSelectPost({pageSize: MAX_SELECT_SIZE});
  gameGoodsCatalogueEntityClassifyIdDropdownList.value = list.data.data ?? [];
  filteredClassifyIdList.value = [...gameGoodsCatalogueEntityClassifyIdDropdownList.value];
};

const beforeOpen = () => {


  getGameGoodsCatalogueEntityClassifyIdDropdownList()
}

const isEditor = computed({
  get: () => dialogRef.value?.isEditor,
  set: (val) => { if (dialogRef.value) dialogRef.value.isEditor = val },
})

const openDialog = (row: any) => {
  dialogRef.value?.openDialog(row)
}

defineExpose({openDialog, isEditor})
</script>
