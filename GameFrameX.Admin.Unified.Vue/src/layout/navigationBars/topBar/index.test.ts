import {mount, flushPromises} from '@vue/test-utils';
import {beforeEach, expect, test, vi} from 'vitest';
import {createPinia, setActivePinia} from 'pinia';
import PrimeVue from 'primevue/config';
import TopBar from './index.vue';
import {gameAreaPagePost} from '../../../api/gameArea';

const {userStore, application} = vi.hoisted(() => ({
  userStore: {isSuperAdmin: true, userInfos: {authBtnList: [] as string[]}},
  application: {selectedApplicationId: '', applications: [], loading: false, loadFailed: false},
}));
vi.mock('../../../stores/userInfo', () => ({useUserInfoStore: () => userStore}));
vi.mock('../../../stores/application', () => ({useApplicationStore: () => application}));
vi.mock('../../../api/gameArea', () => ({gameAreaPagePost: vi.fn()}));
vi.mock('vue-i18n', () => ({useI18n: () => ({t: (key: string) => key})}));
vi.mock('./UserDropdown.vue', () => ({__esModule: true, default: {template: '<div />'}}));
const pageRequest = vi.mocked(gameAreaPagePost);

beforeEach(() => {
  setActivePinia(createPinia());
  vi.stubGlobal('localStorage', {getItem: () => null, setItem: vi.fn(), removeItem: vi.fn()});
  vi.clearAllMocks();
  userStore.isSuperAdmin = true;
  userStore.userInfos.authBtnList = [];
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

test('已选应用且有区服查询动作时显示区服选择器，不按账号类型绕过权限', async () => {
  application.selectedApplicationId = '101';
  userStore.userInfos.authBtnList = ['gameAreaEntity:page'];
  const wrapper = mount(TopBar, {global: {plugins: [PrimeVue]}});
  await flushPromises();
  expect(wrapper.find('.server-selector').exists()).toBe(true);
  expect(pageRequest).toHaveBeenCalledTimes(1);
  expect(wrapper.text()).toContain('noServersAvailable');
  wrapper.unmount();
});
