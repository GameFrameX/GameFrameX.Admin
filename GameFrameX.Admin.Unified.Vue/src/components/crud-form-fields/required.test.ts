import { mount } from '@vue/test-utils'
import { ref } from 'vue'
import { describe, expect, it } from 'vitest'
import { requiredFieldsKey } from '../form-label'
import { SelectField, TextareaField, TextField } from './index'

describe.each([TextField, TextareaField, SelectField])('CRUD 字段的必填标记 %#', (fieldComponent) => {
  function render(name: string, required?: boolean) {
    return mount(fieldComponent, {
      props: { name, label: '字段名称', ...(required === undefined ? {} : { required }) },
      global: {
        provide: { [requiredFieldsKey]: ref(new Set(['configuredRequired'])) },
        stubs: { FormField: true },
      },
    })
  }

  it('省略 required 时采用表单的校验规则', () => {
    expect(render('configuredRequired').find('.form-label-required').exists()).toBe(true)
    expect(render('configuredOptional').find('.form-label-required').exists()).toBe(false)
  })

  it('保留显式 required 的覆盖行为', () => {
    expect(render('configuredRequired', false).find('.form-label-required').exists()).toBe(false)
    expect(render('configuredOptional', true).find('.form-label-required').exists()).toBe(true)
  })
})
