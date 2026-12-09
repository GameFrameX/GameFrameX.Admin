<template>
  <Dialog v-model:visible="dialogVisible" modal :draggable="draggable" :header="title"
          :style="{ width: typeof width === 'number' ? `${width}px` : width }" class="base-edit-dialog"
          :pt="{ content: { style: { maxHeight: scrollable ? scrollMaxHeight : undefined } } }">
    <Form :key="formKey" ref="formRef" :initialValues="ruleForm" :resolver="resolver" @submit="onFormSubmit">
      <!-- 保持 ID 输入为 hidden，避免浏览器自动填充登录账号，导致新增误走更新接口。 -->
      <InputText type="hidden" name="id" v-model="ruleForm.id" autocomplete="off"/>
      <div class="base-edit-dialog-grid" :style="gridVars">
        <slot :ruleForm="ruleForm" :isEditor="isEditor"/>
      </div>
    </Form>
    <template #footer>
      <slot name="footer">
        <div class="base-edit-dialog-footer">
          <Button severity="secondary" @click="cancel">{{ t('message.common.button.cancel') }}</Button>
          <Button :loading="submitting" @click="submit">{{ t('message.common.button.confirm') }}</Button>
        </div>
      </slot>
    </template>
  </Dialog>
</template>

<script lang="ts" setup>
import {computed} from 'vue'
import {useEditDialog} from '../../composables/useEditDialog'
import {useRequiredFields} from '../../composables/useRequiredFields'
import type {FormRules, ApiFn} from '../../composables/types/crud'

const props = withDefaults(defineProps<{
  title?: string
  width?: string | number
  labelWidth?: string | number
  fieldGap?: string
  draggable?: boolean
  scrollable?: boolean
  scrollMaxHeight?: string
  addApi: ApiFn
  updateApi: ApiFn
  rules?: FormRules
  defaultForm?: () => any
  idCheckMode?: 'game' | 'system'
  cloneStrategy?: 'json' | 'structured' | ((row: any) => any)
  beforeOpen?: (form: any, isEditor: boolean) => any
  beforeSubmit?: (form: any, isEditor: boolean) => any
  afterSubmit?: (form: any, isEditor: boolean) => void
}>(), {
  title: '',
  width: 'min(720px, calc(100vw - 32px))',
  labelWidth: '120px',
  fieldGap: '12px 16px',
  draggable: true,
  scrollable: false,
  scrollMaxHeight: '65vh',
  idCheckMode: 'game',
})

// 表单网格的标签列宽 / 间距通过 CSS 变量下发给字段组（BaseEditFieldGroup）共用，
// 保证弹窗内分组内外标签对齐、间距一致；超长标签请按页面传 labelWidth 覆盖。
const gridVars = computed(() => {
  const lw = props.labelWidth
  return {
    '--bed-label-width': typeof lw === 'number' ? `${lw}px` : (lw || '120px'),
    '--bed-gap': props.fieldGap || '12px 16px',
  } as Record<string, string>
})

const emit = defineEmits<{
  (e: 'reloadTable'): void
}>()

const {
  dialogVisible,
  ruleForm,
  formRef,
  formKey,
  isEditor,
  submitting,
  resolver,
  onFormSubmit,
  openDialog,
  closeDialog,
  cancel,
  submit: doSubmit,
} = useEditDialog({
  addApi: props.addApi,
  updateApi: props.updateApi,
  rules: props.rules,
  defaultForm: props.defaultForm,
  idCheckMode: props.idCheckMode,
  cloneStrategy: props.cloneStrategy,
  beforeOpen: props.beforeOpen,
  beforeSubmit: props.beforeSubmit,
  afterSubmit: (form, editor, response) => {
    props.afterSubmit?.(form, editor, response)
    emit('reloadTable')
  },
})

useRequiredFields(props.rules)

async function submit() {
  await doSubmit()
}

defineExpose({openDialog, isEditor, ruleForm, submit, cancel})
</script>

<style scoped>
.base-edit-dialog {
  max-inline-size: calc(100vw - 32px);
}

.base-edit-dialog :deep(.p-dialog-content) {
  scrollbar-gutter: stable;
}

.base-edit-dialog-grid {
  --bed-columns: minmax(0, var(--bed-label-width, 120px)) minmax(0, 1fr);
  display: grid;
  grid-template-columns: var(--bed-columns);
  gap: var(--bed-gap, 12px 16px);
  align-items: start;
  overflow-wrap: anywhere;
}

.base-edit-dialog-grid :deep(.form-label) {
  align-items: baseline;
  min-inline-size: 0;
  white-space: normal;
}

.base-edit-dialog-grid :deep(:is(.p-select, .p-inputnumber)) {
  inline-size: 100%;
}

.base-edit-dialog-grid :deep(:is(input, textarea, .p-select, .p-multiselect, .p-inputnumber, .p-datepicker, .p-password, .p-autocomplete)) {
  min-inline-size: 0;
  max-inline-size: 100%;
}

.base-edit-dialog-grid :deep(:is(.p-select-label:not(input), .p-multiselect-label)) {
  min-inline-size: 0;
  white-space: normal;
  overflow-wrap: anywhere;
}

.base-edit-dialog-grid :deep(.p-textarea) {
  resize: vertical;
}

.base-edit-dialog-footer {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  justify-content: flex-end;
}

@media (max-width: 640px) {
  .base-edit-dialog-grid {
    --bed-columns: minmax(0, 1fr);
  }

  .base-edit-dialog-footer {
    :deep(.p-button) {
      flex: 1 1 120px;
      min-height: 44px;
    }
  }
}
</style>
