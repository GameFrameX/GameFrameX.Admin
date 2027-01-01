import {expect, test} from 'vitest'
import {createPaymentMatrix} from './paymentMatrix'

test('关闭优先，继承按全包判断冲突，配置精确到环境', () => {
  const parent = {id: '101', packageName: 'master', platformInheritanceMode: 2}
  const child = {id: '104', packageName: 'child', parentPackageId: '101', platformInheritanceMode: 1}
  const slot = {packageId: '101', payChannel: 'apple', isSandbox: false, isEnabled: true}
  const matrix = createPaymentMatrix([parent, child], [slot])
  expect(matrix(parent, 'apple', false)).toBe('configured')
  expect(matrix(child, 'apple', false)).toBe('inherited')
  expect(matrix(child, 'apple', true)).toBe('missing')
  const conflict = createPaymentMatrix([parent, child], [slot, {...slot, packageId: '104', payChannel: 'google', isEnabled: false}])
  expect(conflict(child, 'apple', false)).toBe('conflict')
  expect(conflict({...child, platformInheritanceMode: 3}, 'apple', false)).toBe('disabled')
  expect(createPaymentMatrix([{...parent, platformInheritanceMode: 3}, child], [slot])(child, 'apple', false)).toBe('parentDisabled')
})
