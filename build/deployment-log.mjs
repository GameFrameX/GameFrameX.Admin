// 独立输出到描述符 4。标准输出只返回 curl 状态码，响应内容不能伪造批次状态。
import { readFileSync, writeSync } from 'node:fs';

const [, , event, service, correlationId, contentType, userAgent] = process.argv;
const masked = '[REDACTED]';
const secrets = new Set();
let orderedSecrets;
const sensitive = name => /auth|bearer|cookie|token|secret|password|passwd|pwd|credential|signature|sign$|sig$|key$|accesskey|apikey|connectionstring|databaseurl|dsn$|session|username|email|certificate|private|webhook|location/i.test(name.replace(/[^a-z0-9]/gi, ''));

function remember(value) {
  if (value && typeof value === 'object') {
    Object.values(value).forEach(remember);
  } else if (value != null && String(value).trim()) {
    const text = String(value);
    orderedSecrets = undefined;
    secrets.add(text);
    const bearer = /^(?:Bearer|Basic)\s+(.+)$/i.exec(text);
    if (bearer) secrets.add(bearer[1]);
    secrets.add(text.trim());
    secrets.add(encodeURIComponent(Buffer.from(text).toString()));
    secrets.add(Buffer.from(text).toString('base64'));
    secrets.add(JSON.stringify(text).slice(1, -1));
    for (const match of text.matchAll(/(?:password|pwd|user id|uid|token|secret)\s*=\s*([^;]+)/gi)) secrets.add(match[1].trim());
  }
}

function collect(value) {
  if (!value || typeof value !== 'object') return;
  for (const [name, child] of Object.entries(value)) {
    if (sensitive(name) || /^environments?$/i.test(name)) remember(child);
    else collect(child);
  }
}

function clean(text) {
  // 先匹配完整值，避免较短的重叠凭据使较长值的后半段漏出。
  orderedSecrets ??= [...secrets].filter(Boolean).sort((left, right) => right.length - left.length);
  for (const secret of orderedSecrets) {
    if (text.includes(secret)) text = text.replaceAll(secret, masked);
  }
  // 不拆解自由文本中的凭据、连接串、带用户信息的地址及嵌入式配置。
  if (/["']?(?:environments?|auth|credentials?)["']?\s*[:=]\s*[{[]/i.test(text)) return masked;
  if (/(?:bearer|basic)\s+|(?:auth\w*|cookie|token|pass\w*|pwd|secret|credential\w*|sig\w*|key|user id|uid|server|host|data source|connectionstring)["'\s]*[:=]|:\/\/|-----BEGIN |\beyJ[\w-]+\.[\w-]+\./i.test(text)) return masked;
  return text;
}

function sanitize(value, environment = false) {
  if (Array.isArray(value)) return value.map(item => sanitize(item));
  if (value && typeof value === 'object') {
    return Object.fromEntries(Object.entries(value).map(([name, child]) => {
      const structured = /^(auth|environments?)$/i.test(name) && child && typeof child === 'object' && !Array.isArray(child);
      const hide = environment || (sensitive(name) && !structured);
      return [clean(name), hide ? masked : sanitize(child, /^environments?$/i.test(name))];
    }));
  }
  if (typeof value === 'string') return clean(value);
  return secrets.has(String(value)) ? masked : value;
}

function emit(fields) {
  const record = JSON.stringify({ time: new Date().toISOString(), service, correlationId, event, ...fields });
  // 每条记录单行且带固定前缀，转义流水线指令和 Unicode 行分隔符。
  const safe = record.replace(/[:]{2}|##|\x7f|[\u0080-\u009f\u2028\u2029\u202a-\u202e\u2066-\u2069]/g,
    match => [...match].map(character => '\\u' + character.charCodeAt(0).toString(16).padStart(4, '0')).join(''));
  const bytes = Buffer.from('[DEPLOY] ' + safe + '\n');
  let offset = 0;
  while (offset < bytes.length) offset += writeSync(4, bytes, offset, bytes.length - offset);
}

function request(input) {
  const endpoint = new URL(process.env.DEPLOY_API_URL);
  const query = [...endpoint.searchParams].map(([name]) => [clean(name), masked]);
  const path = endpoint.pathname.endsWith('/createAndStart') ? '/createAndStart' : '/' + masked;
  const body = JSON.parse(input);
  emit({
    method: 'POST', url: endpoint.protocol + '//' + masked + path, query,
    headers: {
      explicit: { Authorization: 'Bearer ' + masked, 'Content-Type': contentType },
      inferred: {
        Host: { value: masked, source: '请求 URL' },
        'User-Agent': { value: userAgent, source: 'curl 版本与默认格式' },
        'Content-Length': { value: input.length, source: '请求体字节数' },
        Accept: { value: '*/*', source: 'curl 默认值' }
      }
    },
    body: sanitize(body)
  });
}

function decodeResponse(bytes, status) {
  const headers = [];
  let body;
  try {
    let text = new TextDecoder('utf-8', { fatal: true }).decode(bytes);
    while (text.startsWith('HTTP/')) {
      const boundary = /\r?\n\r?\n/.exec(text);
      if (!boundary) throw Error();
      const [line, ...lines] = text.slice(0, boundary.index).split(/\r?\n/);
      const code = /^HTTP\/[\d.]+ (\d{3})\b/.exec(line)?.[1];
      if (!code) throw Error();
      for (const header of lines) {
        const match = /^([^:\s]+):\s*(.*)$/.exec(header);
        if (!match) throw Error();
        const [, name, value] = match;
        headers.push([name, value]);
        if (sensitive(name)) {
          remember(value);
          for (const part of value.matchAll(/(?:^|;\s*)[^=;]+=([^;]+)/g)) remember(part[1]);
        }
      }
      text = text.slice(boundary.index + boundary[0].length);
      if (code === status) break;
    }
    if (!text) body = '[空响应]';
    else {
      try {
        const parsed = JSON.parse(text);
        collect(parsed);
        body = sanitize(parsed);
      } catch {
        body = '[非 JSON 或解析失败，已隐藏原文]';
      }
    }
    return { headers: headers.map(([name, value]) => [clean(name), sensitive(name) ? masked : clean(value)]), body };
  } catch {
    return { headers: [], body: '[响应头或 UTF-8 解析失败，已隐藏原文]' };
  }
}

function response(input) {
  const separator = input.lastIndexOf(10);
  const code = Number(input.subarray(separator + 1).toString());
  const boundary = input.lastIndexOf(10, separator - 1);
  const metadata = /^(\d{3}) (\d+(?:\.\d+)?)$/.exec(input.subarray(boundary + 1, separator).toString());
  const status = metadata?.[1] ?? '000';
  const reasons = { 6: '域名解析失败', 7: '连接失败', 18: '响应不完整', 28: '请求超时', 35: 'TLS 握手失败', 60: '证书验证失败' };
  emit({ status, durationSeconds: metadata ? Number(metadata[2]) : null,
    transportError: code ? { code, reason: reasons[code] ?? 'curl 传输失败' } : null,
    ...(metadata ? decodeResponse(input.subarray(0, boundary), status) : { headers: [], body: '[缺少传输元数据，已隐藏原文]' }) });
  writeSync(1, status);
  process.exitCode = code || (metadata ? 0 : 1);
}

try {
  for (const [name, value] of Object.entries(process.env)) {
    if (/^DEPLOY_.*_ENVIRONMENTS$/.test(name)) remember(JSON.parse(value));
    else if (name !== 'DEPLOY_AUTH_REGISTRY' && (sensitive(name) || /^DEPLOY_(API_URL|NETWORK_NAME|NETWORK_SUBNET|NETWORK_GATEWAY|.*_CONTAINER_NAME)$/.test(name))) remember(value);
  }
  const endpoint = new URL(process.env.DEPLOY_API_URL);
  remember(endpoint.hostname);
  remember(endpoint.username);
  remember(endpoint.password);
  for (const value of endpoint.searchParams.values()) remember(value);
  const input = readFileSync(0);
  if (event === 'request') request(input);
  else response(input);
} catch {
  emit({ error: '日志处理失败，已隐藏原文' });
  process.exitCode = 1;
}
