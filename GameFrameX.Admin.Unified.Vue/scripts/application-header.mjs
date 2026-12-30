// OpenAPI 的标准 header 参数是应用上下文唯一来源。先提取，避免生成调用者可填写的应用 ID。
export function extractApplicationHeaders(spec) {
    const requirements = new Map();
    for (const [path, item] of Object.entries(spec.paths)) {
        for (const [method, operation] of Object.entries(item)) {
            if (!/^(get|post|put|delete|patch|head|options|trace)$/.test(method)) continue;
            const key = method.toUpperCase() + ':' + path;
            const isApplicationHeader = parameter =>
                parameter.in === 'header' && parameter.name.toLowerCase() === 'x-application-id';
            const headers = (operation.parameters ?? []).filter(isApplicationHeader);
            if (headers.length > 1) throw new Error(key + ' 重复声明应用头');
            requirements.set(key, !headers.length ? 'none' : headers[0].required ? 'required' : 'optional');
            if (headers.length) operation.parameters = operation.parameters.filter(parameter => !isApplicationHeader(parameter));
        }
    }
    if (![...requirements.values()].includes('required')) throw new Error('OpenAPI 缺少必填应用头，请重新导出 Admin 契约');
    return requirements;
}
