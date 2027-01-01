import {expect, test, vi} from 'vitest';
import {convertRoutesToMenuItems} from './menuConverter';

vi.mock('../../i18n/index', () => ({t: (key: string) => key}));

test('直接保留后端菜单树，不进行旧作用域元数据筛选', () => {
  const routes = [
    {path: '/application/101/dashboard', meta: {title: 'Overview'}, children: [
      {path: '/application/101/dashboard/home', meta: {title: 'Home'}},
    ]},
    {path: '/application/101/serverCenter', meta: {title: 'Servers'}, children: [
      {path: '/application/101/serverCenter/gameAreaEntity', meta: {title: 'Areas'}},
      {path: '/application/101/serverCenter/hidden', meta: {isHide: true}},
    ]},
  ];
  const items = convertRoutesToMenuItems(routes, key => key);
  expect(items.map(item => item.key)).toEqual(['/application/101/dashboard', '/application/101/serverCenter']);
  expect(items[1].items?.map(item => item.route)).toEqual(['/application/101/serverCenter/gameAreaEntity']);
});
