import {describe, expect, it} from 'vitest';
import {applicationContextPath, applicationDestination, applicationFromPath, loginDestination} from './applicationPath';

describe('应用路由作用域', () => {
    it('保留长整型标识并只替换首段应用', () => {
        const path = '/application/9223372036854775806/audit/application';
        expect(applicationFromPath(path)).toBe('9223372036854775806');
        expect(applicationDestination(path, '102')).toBe('/application/102/audit/application');
        expect(applicationDestination('/platform/system/applications', '102')).toBe('/application/102');
    });
    it.each(['0', '001', '-1', '1.2', '1x', '10000000000000000000', '%31'])('拒绝非标准应用标识 %s', id => {
        expect(applicationFromPath('/application/' + id + '/dashboard/home')).toBe('');
        expect(applicationDestination('/platform/system/user', id)).toBe(applicationContextPath);
    });
    it('拒绝重复登录回跳参数', () => {
        expect(loginDestination(['/platform/system/user'])).toBe('/');
    });
    it.each(['https://example.org', '//example.org', '/platform/../login', '/application/123/%2e%2e/login',
        '/login', '/system/user', '/application/1\\example.org'])('拒绝非法登录回跳 %s', value => {
        expect(loginDestination(value)).toBe('/');
    });
});
