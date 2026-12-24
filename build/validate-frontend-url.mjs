import { readFileSync } from 'node:fs';
import { isIP } from 'node:net';
import { URL } from 'node:url';

// 只校验，不能把 URL 解析后的规范化结果写回前端配置。
function validAddress(value) {
    // WHATWG 解析器会忽略部分空白、修复缺失的斜杠。先检查写入 JS 字符串的原文。
    if (typeof value !== 'string' || /[^A-Za-z0-9._~:/?#\[\]@!$&'()*+,;=%-]/.test(value)) {
        return false;
    }
    if (/%(?![0-9a-f]{2})|%(?:0[0-9a-f]|1[0-9a-f]|7f)/i.test(value)) {
        return false;
    }
    const authority = /^https:\/\/(\[[0-9a-f:.]+\]|[a-z0-9.-]+)(?::[0-9]+)?(?:[/?#]|$)/i.exec(value);
    if (!authority) {
        return false;
    }

    // 浏览器同源的 WHATWG 解析规则会检查每个 Punycode 标签并拒绝非法 IDN。
    const address = new URL(value);
    if (address.port === '0') {
        return false;
    }
    const host = authority[1].replace(/\.$/, '');
    if (host.startsWith('[')) {
        return isIP(host.slice(1, -1)) === 6;
    }
    // URL 会把缩写、八进制和十六进制 IPv4 规范化，正式配置只允许标准点分十进制。
    if (isIP(address.hostname) === 4) {
        return isIP(host) === 4;
    }
    return host.length <= 253 && host.split('.').every(
        label => /^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$/i.test(label)
    );
}

try {
    const settings = JSON.parse(readFileSync(0, 'utf8'));
    process.exitCode = validAddress(settings.VITE_API_URL) ? 0 : 1;
} catch {
    // URL 异常中包含原文，由调用方统一给出脱敏提示。
    process.exitCode = 1;
}
