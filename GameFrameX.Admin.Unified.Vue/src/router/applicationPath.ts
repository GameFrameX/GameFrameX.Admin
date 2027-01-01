export const applicationContextPath = '/platform/application/context';
const applicationPrefix = /^\/application\/([1-9]\d{0,18})(?=\/|$)/;

export function applicationFromPath(path: string): string {
    return applicationPrefix.exec(path)?.[1] ?? '';
}

export function applicationDestination(path: string, id: string): string {
    if (!/^[1-9]\d{0,18}$/.test(id)) return applicationContextPath;
    const prefix = '/application/' + id;
    return applicationFromPath(path) ? path.replace(applicationPrefix, prefix) : prefix;
}

export function loginDestination(value: unknown): string {
    if (typeof value !== 'string' || /[\\\x00-\x1f]/.test(value)) return '/';
    const path = value.split(/[?#]/, 1)[0];
    if (!path.startsWith('/platform/') && !applicationFromPath(path)) return '/';
    if (path.split('/').some(segment => /^(?:\.|%2e){1,2}$/i.test(segment))) return '/';
    return value;
}
