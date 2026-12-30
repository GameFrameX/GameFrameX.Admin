import { flushPromises, mount } from '@vue/test-utils'
import { expect, test, vi } from 'vitest'
import BaseActionDialog from './index.vue'

vi.mock('../../i18n', () => ({ t: (key: string) => key }))

function renderDialog(onSubmit: () => Promise<boolean>, confirmDisabled = false) {
  return mount(BaseActionDialog, {
    props: { visible: true, title: '操作', confirmLabel: '执行', onSubmit, confirmDisabled },
    slots: { default: '<input value="保留输入" />' },
    global: {
      stubs: {
        Dialog: {
          name: 'Dialog',
          props: ['visible', 'closable', 'closeOnEscape', 'dismissableMask'],
          template: '<section><slot /><slot name="footer" /></section>',
        },
        Button: {
          props: ['label', 'disabled'],
          template: '<button :disabled="disabled">{{ label }}</button>',
        },
      },
    },
  })
}

test('提交期间锁定关闭、取消与重复提交，成功后只关闭一次', async () => {
  let complete!: (result: boolean) => void
  const submit = vi.fn(() => new Promise<boolean>(resolve => { complete = resolve }))
  const wrapper = renderDialog(submit)
  const [cancel, confirm] = wrapper.findAll('button')
  await Promise.all([confirm.trigger('click'), confirm.trigger('click')])
  expect(submit).toHaveBeenCalledTimes(1)
  expect(cancel.element.disabled).toBe(true)
  expect(confirm.element.disabled).toBe(true)
  const dialog = wrapper.getComponent({ name: 'Dialog' })
  expect(dialog.props()).toMatchObject({ closable: false, closeOnEscape: false, dismissableMask: false })
  dialog.vm.$emit('update:visible', false)
  expect(wrapper.emitted('update:visible')).toBeUndefined()
  complete(true)
  await flushPromises()
  expect(wrapper.emitted('success')).toHaveLength(1)
  expect(wrapper.emitted('update:visible')).toEqual([[false]])
})

test('校验不通过和接口异常保留输入，允许再次提交', async () => {
  const submit = vi.fn().mockResolvedValueOnce(false).mockRejectedValueOnce(new Error('失败')).mockResolvedValueOnce(true)
  const wrapper = renderDialog(submit)
  const confirm = wrapper.findAll('button')[1]
  for (let attempt = 0; attempt < 2; attempt++) {
    await confirm.trigger('click')
    await flushPromises()
    expect(wrapper.emitted('update:visible')).toBeUndefined()
    expect(wrapper.emitted('success')).toBeUndefined()
    expect(wrapper.get('input').element.value).toBe('保留输入')
    expect(confirm.element.disabled).toBe(false)
  }
  await confirm.trigger('click')
  await flushPromises()
  expect(wrapper.emitted('success')).toHaveLength(1)
})

test('确认门禁禁用提交，取消独立通知业务清理', async () => {
  const submit = vi.fn()
  const wrapper = renderDialog(submit, true)
  const [cancel, confirm] = wrapper.findAll('button')
  await confirm.trigger('click')
  await cancel.trigger('click')
  expect(submit).not.toHaveBeenCalled()
  expect(wrapper.emitted('cancel')).toHaveLength(1)
  expect(wrapper.emitted('update:visible')).toEqual([[false]])
})

test('外部关闭再打开时，旧提交不能关闭新弹窗', async () => {
  let complete!: (result: boolean) => void
  const wrapper = renderDialog(() => new Promise(resolve => { complete = resolve }))
  await wrapper.findAll('button')[1].trigger('click')
  await wrapper.setProps({ visible: false })
  await wrapper.setProps({ visible: true })
  complete(true)
  await flushPromises()
  expect(wrapper.emitted('success')).toBeUndefined()
  expect(wrapper.emitted('update:visible')).toBeUndefined()
})
