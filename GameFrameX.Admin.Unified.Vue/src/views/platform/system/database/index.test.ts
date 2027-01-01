import { mount } from '@vue/test-utils'
import { expect, test, vi } from 'vitest'
import { authDirective } from '../../../../directive/authDirective'
import DatabasePage from './index.vue'

const { user } = vi.hoisted(() => ({ user: { isSuperAdmin: false, userInfos: { authBtnList: [] as string[] } } }))
vi.mock('../../../../stores/userInfo', () => ({ useUserInfoStore: () => user }))
vi.mock('../../../../api/systemDatabase', () => ({ systemDatabaseListGet: async () => ({ data: { data: ['main'] } }) }))

vi.mock('../../../../utils/message.ts', () => ({}))
vi.mock('../../../../components/crud-data-table/index.vue', () => ({ default: { name: 'CrudDataTable' } }))
vi.mock('./component/AddColumn.vue', () => ({ default: {} }))
vi.mock('./component/AddTable.vue', () => ({ default: {} }))
vi.mock('./component/EditColumn.vue', () => ({ default: {} }))
vi.mock('./component/EditTable.vue', () => ({ default: {} }))

vi.mock('../../../../i18n/index', () => ({ t: (key: string) => key }))

const labels = {
    addTable: 'system.database.addTable',
    updateTable: 'system.database.editTable',
    deleteTable: 'system.database.deleteTableBtn',
    addColumn: 'system.database.addColumn',
    updateColumn: 'common.button.edit',
    deleteColumn: 'common.button.delete',
}

function visibleActions(superAdministrator: boolean, keys: string[]) {
    user.isSuperAdmin = superAdministrator
    user.userInfos.authBtnList = keys
    const wrapper = mount(DatabasePage, {
        shallow: true,
        global: {
            plugins: [authDirective],
            directives: { 'block-loading': {} },
            stubs: {
                Card: { template: '<section><slot name="content" /></section>' },
                Button: { template: '<button><slot /></button>' },
                CrudDataTable: {
                    props: ['columns'],
                    template: '<section><template v-for="column in columns" :key="column.field"><slot v-if="column.bodyKey" :name="`body-${column.bodyKey}`" :data="{}" /></template></section>',
                },
            },
        },
    })
    try {
        return wrapper.findAll('button').filter(button => button.isVisible()).map(button => button.text())
    } finally {
        wrapper.unmount()
    }
}

test.each(Object.entries(labels))('数据库动作 %s 仅对获该项授权的平台超管显示', (action, label) => {
    const key = 'systemDatabase:' + action
    expect(visibleActions(false, [key])).toEqual([])
    expect(visibleActions(true, [])).toEqual([])
    expect(visibleActions(true, ['systemDatabase:list'])).toEqual([])
    expect(visibleActions(true, ['other:' + action])).toEqual([])
    expect(visibleActions(true, [key])).toEqual([label])
})
