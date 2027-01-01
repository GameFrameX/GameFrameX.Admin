import {mount, flushPromises} from '@vue/test-utils';
import {beforeEach, expect, test, vi} from 'vitest';
import {createPinia, setActivePinia} from 'pinia';
import PrimeVue from 'primevue/config';
import Select from 'primevue/select';
import {showConfirm} from '../../../utils/message';
import TopBar from './index.vue';
import {gameAreaPagePost} from '../../../api/gameArea';

const {userStore, application} = vi.hoisted(() => ({
  userStore: {isSuperAdmin: true, userInfos: {authBtnList: [] as string[]}},
  application: {pageEdited: false, selectApplication: vi.fn(), selectedApplicationId: '', applications: [], loading: false, loadFailed: false},
}));
vi.mock('../../../stores/userInfo', () => ({useUserInfoStore: () => userStore}));
vi.mock('../../../stores/application', () => ({useApplicationStore: () => application}));
vi.mock('../../../api/gameArea', () => ({gameAreaPagePost: vi.fn()}));
vi.mock('../../../utils/message', () => ({showConfirm: vi.fn()}));
vi.mock('vue-i18n', () => ({useI18n: () => ({t: (key: string) => key})}));
vi.mock('./UserDropdown.vue', () => ({__esModule: true, default: {template: '<div />'}}));
const pageRequest = vi.mocked(gameAreaPagePost);

beforeEach(() => {
  setActivePinia(createPinia());
  vi.stubGlobal('localStorage', {getItem: () => null, setItem: vi.fn(), removeItem: vi.fn()});
  vi.clearAllMocks();
  userStore.isSuperAdmin = true;
  userStore.userInfos.authBtnList = [];
  application.pageEdited = false;
  application.selectedApplicationId = '';
  pageRequest.mockResolvedValue({data: {data: {items: []}}} as unknown as Awaited<ReturnType<typeof gameAreaPagePost>>);
});

test('未选择授权应用时不挂载区服选择器', async () => {
  const wrapper = mount(TopBar, {global: {plugins: [PrimeVue]}});
  await flushPromises();
  expect(wrapper.find('.server-selector').exists()).toBe(false);
  expect(pageRequest).not.toHaveBeenCalled();
  wrapper.unmount();
});

test.each([true, false])('已选应用且有区服权限时仍隐藏顶栏选服（超管 %s）', async isSuperAdmin => {
  userStore.isSuperAdmin = isSuperAdmin;
  application.selectedApplicationId = '101';
  userStore.userInfos.authBtnList = ['gameAreaEntity:page'];
  const wrapper = mount(TopBar, {global: {plugins: [PrimeVue]}});
  await flushPromises();
  expect(wrapper.find('.server-selector').exists()).toBe(false);
  expect(pageRequest).not.toHaveBeenCalled();
  expect(wrapper.find('.application-selector').exists()).toBe(true);
  wrapper.unmount();
});

test('取消切换应用时保留原应用和编辑状态', async () => {
  application.selectedApplicationId = '101';
  application.pageEdited = true;
  vi.mocked(showConfirm).mockResolvedValueOnce(false);
  const wrapper = mount(TopBar, {global: {plugins: [PrimeVue]}});
  wrapper.getComponent(Select).vm.$emit('update:modelValue', '202');
  await flushPromises();
  expect(showConfirm).toHaveBeenCalledOnce();
  expect(application.selectApplication).not.toHaveBeenCalled();
  expect(wrapper.getComponent(Select).props('modelValue')).toBe('101');
  expect(application.pageEdited).toBe(true);
  wrapper.unmount();
});
