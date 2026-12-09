<template>
  <FormLabel :name="name" :required="required">{{ label }}</FormLabel>
  <FormField :name="name" v-slot="{ props: fieldProps, invalid, error }">
    <FieldHelp
      :name="name"
      :label="label"
      :hint="hint"
      kind="select"
      :required="required"
      :maxLength="resolveMaxLength()"
    >
      <Select
        v-bind="{...fieldProps, ...attrs}"
        v-model="value"
        :options="options"
        :optionLabel="optionLabel"
        :optionValue="optionValue"
        :placeholder="placeholder"
        class="w-full"
      />
    </FieldHelp>
    <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
  </FormField>
</template>

<script lang="ts" setup>
import {useAttrs} from 'vue'
import FormField from '@primevue/forms/formfield'
import Select from 'primevue/select'
import Message from 'primevue/message'
import {FormLabel} from '../form-label'
import FieldHelp from '../form-help-text/FieldHelp.vue'

defineOptions({inheritAttrs: false})

withDefaults(defineProps<{
  name: string
  label: string
  options?: any[]
  optionLabel?: string
  optionValue?: string
  placeholder?: string
  required?: boolean
  /** 字段说明文案；不传时由字段名/控件类型推导 */
  hint?: string
}>(), {required: undefined})

const value = defineModel<any>()
const attrs = useAttrs()

// maxlength 由调用方以原生属性传入，这里收窄类型后用于说明文案（Select 本身无长度限制）。
function resolveMaxLength(): string | number | undefined {
  const raw = attrs.maxlength
  return typeof raw === 'number' || typeof raw === 'string' ? raw : undefined
}
</script>
