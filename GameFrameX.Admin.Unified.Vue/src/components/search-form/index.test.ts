import { mount } from '@vue/test-utils'
import { expect, test } from 'vitest'
import SearchForm from './index.vue'

function renderSearch() {
  const modelValue = Object.freeze({ searchKey: 'abc', channel: 'old', applicationId: 17 })
  const wrapper = mount(SearchForm, {
    props: {
      modelValue,
      fields: [{ key: 'channel', label: '渠道', type: 'select', optionValue: 'code' }],
    },
    global: {
      directives: { auth: () => {} },
      renderStubDefaultSlot: true,
      stubs: { Button: true, InputText: true, AutoComplete: true, IconField: true, InputIcon: true },
    },
  })
  return { wrapper, modelValue }
}

test('关键字输入与渠道选择均通过事件返回新值，保留应用范围', () => {
  const { wrapper, modelValue } = renderSearch()
  wrapper.getComponent({ name: 'InputText' }).vm.$emit('update:modelValue', 'new')
  wrapper.getComponent({ name: 'AutoComplete' }).vm.$emit('update:modelValue', { code: 'new' })
  wrapper.getComponent({ name: 'AutoComplete' }).vm.$emit('update:modelValue', null)
  expect(wrapper.emitted('update:modelValue')).toEqual([
    [{ ...modelValue, searchKey: 'new' }],
    [{ ...modelValue, channel: 'new' }],
    [{ ...modelValue, channel: null }],
  ])
})

test('重置只清空声明字段与默认关键字并触发查询', async () => {
  const { wrapper } = renderSearch()
  await wrapper.findAllComponents({ name: 'Button' })[1].trigger('click')
  expect(wrapper.emitted('update:modelValue')).toEqual([[{ searchKey: null, channel: null, applicationId: 17 }]])
  expect(wrapper.emitted('reset')).toHaveLength(1)
  expect(wrapper.emitted('query')).toHaveLength(1)
})
