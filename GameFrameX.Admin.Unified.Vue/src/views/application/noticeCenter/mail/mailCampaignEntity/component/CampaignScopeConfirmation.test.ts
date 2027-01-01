import { mount } from '@vue/test-utils'
import { expect, test, vi } from 'vitest'
import CampaignScopeConfirmation from './CampaignScopeConfirmation.vue'

vi.mock('../../../../../../stores/application', () => ({
  useApplicationStore: () => ({ selectedApplicationId: '17', applications: [{ name: '测试应用', id: '17' }] }),
}))
vi.mock('../../../../../../i18n', () => ({ t: (key: string) => key.split('.').pop() }))

function renderScope(serverIdsJson: string) {
  return mount(CampaignScopeConfirmation, {
    props: {
      modelValue: false,
      campaign: {
        serverIdsJson, channelIdsJson: '[7]', minLevel: 20, maxLevel: 0,
        attachmentsJson: '[{"rewardType":1,"itemId":123,"amount":5}]',
      },
    },
    global: { stubs: {
      Checkbox: { template: '<input type="checkbox" @change="$emit(\'update:modelValue\', true)" />' },
      Message: { template: '<div><slot /></div>' },
    } },
  })
}

test('空区服仍保留渠道、等级和附件，勾选才允许确认', async () => {
  const wrapper = renderScope('[]')
  for (const text of ['测试应用', 'serverIds：unrestricted', 'channelIds：7', 'minLevel：20', 'maxLevel：unrestricted', '123']) {
    expect(wrapper.text()).toContain(text)
  }
  expect(wrapper.emitted('update:modelValue')).toBeUndefined()
  await wrapper.get('input').setValue(true)
  expect(wrapper.emitted('update:modelValue')).toEqual([[true]])
})

test.each(['[', '{}', '[null]'])('非法配置 %s 不允许确认', serverIdsJson => {
  const wrapper = renderScope(serverIdsJson)
  expect(wrapper.text()).toContain('invalidAudience')
  expect(wrapper.find('input').exists()).toBe(false)
})
