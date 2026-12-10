<template>
  <div class="field-help">
    <div class="field-help-control">
      <div class="field-help-input">
        <slot :descriptionId="expanded ? helpId : undefined"/>
      </div>
      <button
        v-if="hasHelp"
        type="button"
        class="field-help-toggle"
        :aria-expanded="expanded"
        :aria-controls="helpId"
        :aria-label="buttonLabel"
        @click="expanded = !expanded"
      >
        <faCircleQuestion class="field-help-icon" aria-hidden="true"/>
      </button>
    </div>
    <FormHelpText v-show="expanded" :id="helpId" class="field-help-text">
      <span v-if="description" class="field-help-line">{{ description }}</span>
      <span v-if="requiredText" class="field-help-line">{{ requiredText }}</span>
      <span v-if="rangeText" class="field-help-line">{{ rangeText }}</span>
      <span v-if="minimumText" class="field-help-line">{{ minimumText }}</span>
      <span v-if="maximumText" class="field-help-line">{{ maximumText }}</span>
      <span v-if="lengthText" class="field-help-line">{{ lengthText }}</span>
    </FormHelpText>
  </div>
</template>

<script lang="ts" setup>
import {computed, inject, ref, useId} from 'vue'
import {useI18n} from 'vue-i18n'
import {requiredFieldsKey} from '../form-label'
import {faCircleQuestion} from '../../utils/icons'
import FormHelpText from './index.vue'
import {fieldPurposeKeys} from './fieldPurpose'

/** 控件类型，决定没有字段用途说明时使用的兜底文案 */
type FieldHelpKind =
    | 'text'
    | 'textarea'
    | 'select'
    | 'multiselect'
    | 'number'
    | 'date'
    | 'datetime'
    | 'password'
    | 'toggle'
    | 'choice'
    | 'file'
    | 'json'
    | 'color'
    | 'chips'

const props = withDefaults(defineProps<{
    /** 字段名：用于查找字段用途说明与表单必填规则 */
    name?: string
    /** 字段标题：用于生成帮助按钮的可读名称 */
    label?: string
    /** 直接指定的说明文案，优先于字段用途与控件类型文案 */
    hint?: string
    /** 控件类型 */
    kind?: FieldHelpKind
    /** 是否必填；不传时按表单的必填规则推断，显式 false 表示不必填 */
    required?: boolean
    /** 取值下限 */
    min?: string | number
    /** 取值上限 */
    max?: string | number
    /** 最大长度 */
    maxLength?: string | number
}>(), {required: undefined})

const {t} = useI18n()

/** 默认收起，点击图标后在字段下方展开说明 */
const expanded = ref(false)
const helpId = useId()
const injectedRequiredFields = inject(requiredFieldsKey, undefined)

const isRequired = computed(() => {
    if (props.required === true) return true
    if (props.required === false) return false
    if (props.name && injectedRequiredFields?.value) {
        return injectedRequiredFields.value.has(props.name)
    }
    return false
})

/** 字段用途说明的完整 i18n key（common.fieldHelp.*） */
const purposeKey = computed(() => (props.name ? fieldPurposeKeys[props.name] : undefined))

/** 说明文案：显式 hint > 字段用途 > 控件类型，只取其一，避免重复表述 */
const description = computed(() => {
    if (props.hint) return props.hint
    const key = purposeKey.value
    if (key) return t(key)
    if (props.kind) return t(`common.fieldHelp.${props.kind}`)
    return ''
})

const requiredText = computed(() => (isRequired.value ? t('common.fieldHelp.required') : ''))

const rangeText = computed(() =>
    props.min !== undefined && props.max !== undefined
        ? t('common.fieldHelp.range', {min: props.min, max: props.max})
        : '',
)

const minimumText = computed(() =>
    props.min !== undefined && props.max === undefined ? t('common.fieldHelp.minimum', {min: props.min}) : '',
)

const maximumText = computed(() =>
    props.max !== undefined && props.min === undefined ? t('common.fieldHelp.maximum', {max: props.max}) : '',
)

const lengthText = computed(() =>
    props.maxLength !== undefined ? t('common.fieldHelp.length', {max: props.maxLength}) : '',
)

const buttonLabel = computed(() =>
    props.label ? t('common.fieldHelp.toggleNamed', {label: props.label}) : t('common.fieldHelp.buttonLabel'),
)

const hasHelp = computed(() =>
    Boolean(
        description.value ||
        requiredText.value ||
        rangeText.value ||
        minimumText.value ||
        maximumText.value ||
        lengthText.value,
    ),
)
</script>

<style scoped lang="scss">
.field-help {
    display: flex;
    flex-direction: column;
    width: 100%;
    min-width: 0;
}

.field-help-control {
    display: flex;
    align-items: center;
    gap: 6px;
    min-width: 0;
}

.field-help-input {
    flex: 1 1 auto;
    min-width: 0;
}

/* 窄屏下允许输入控件收缩，避免撑破表单列宽 */
.field-help-input > :deep(*) {
    max-width: 100%;
    min-width: 0;
}

.field-help-toggle {
    flex: 0 0 auto;
    display: inline-flex;
    align-items: center;
    justify-content: center;
    width: 26px;
    height: 26px;
    padding: 0;
    border: none;
    border-radius: 50%;
    background: transparent;
    color: var(--p-text-muted-color);
    cursor: pointer;
}

.field-help-toggle:hover {
    background: var(--p-content-hover-background);
    color: var(--p-primary-color);
}

.field-help-toggle:focus-visible {
    outline: 2px solid var(--p-primary-color);
    outline-offset: 1px;
}

.field-help-icon {
    width: 14px;
    height: 14px;
}

/* 说明文案按整字段宽度换行，长地址/长路径不撑破布局 */
.field-help-text {
    max-width: 100%;
    overflow-wrap: anywhere;
}

.field-help-line {
    display: block;
}

.field-help-line + .field-help-line {
    margin-top: 2px;
}
</style>
