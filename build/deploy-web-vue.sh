#!/usr/bin/env bash
set -euo pipefail

# =============================================================================
# Web Vue 部署脚本
#
# 通过 HTTP POST 触发远程部署 API
# 所有配置通过环境变量传入 (由 GitHub Actions Secrets 提供)
#
# 日志约定：只输出服务名、HTTP 状态和结果。请求体、响应体、环境变量和
# 部署地址一律不打印；请求体经管道交给 curl，响应体直接丢弃，不落临时文件。
#
# 请求约定：参数检查和请求体组装全部在内存里完成，确认得到单个完整 JSON
# 对象之后才启动 curl，任何一步失败都是零请求。鉴权头和部署地址经配置流
# 交给 curl，请求体的值取自 jq 自己的环境：凭据不进任何进程的参数。
# 仓库凭据要么用户名和密码都配，要么都不配（匿名拉取）；只配一半在发请求前拒绝。
# =============================================================================

# xtrace 会把密钥和仓库凭据展开进日志，脚本一开始就关掉。
if [[ $- == *x* ]]; then
  echo "[DEPLOY] 检测到 xtrace，已关闭：跟踪输出会把密钥和仓库凭据写进日志" >&2
  set +x
fi

SERVICE="web-vue"

if [ -z "${DEPLOY_API_URL:-}" ]; then
  echo "[SKIP] DEPLOY_API_URL 未配置，跳过部署"
  exit 0
fi

# 部署 API 按 Bearer 令牌鉴权（值 = Docker.Admin 的 DOCKER_ADMIN_API_KEY）。
# 缺失即中止：不发无鉴权请求，也不把部署静默跳过。
DEPLOY_API_KEY="${DEPLOY_API_KEY:-}"
DEPLOY_API_KEY="${DEPLOY_API_KEY//[[:space:]]/}"
if [ -z "${DEPLOY_API_KEY}" ]; then
  echo "[ERROR] DEPLOY_API_KEY 未配置，无法通过部署 API 鉴权，已中止部署" >&2
  exit 1
fi

# 参数检查：只在内存里做，任何一项不通过都在发出请求之前退出。
for name in IMAGE_TAG DEPLOY_AUTH_USERNAME DEPLOY_AUTH_PASSWORD DEPLOY_AUTH_REGISTRY \
            DEPLOY_NETWORK_NAME \
            DEPLOY_WEB_VUE_CONTAINER_NAME \
            DEPLOY_WEB_VUE_PORTS DEPLOY_WEB_VUE_VOLUMES DEPLOY_WEB_VUE_ENVIRONMENTS; do
  if [ -z "${!name+x}" ]; then
    echo "[ERROR] 缺少部署参数 ${name}" >&2
    exit 1
  fi
done

# 仓库凭据要么用户名和密码都配，要么都不配（匿名拉取公开镜像）。只配一半在任何
# 需要登录的仓库都拉不下来，而 Docker.Admin 会先删旧容器再拉镜像。这里只判断是否
# 为空或纯空白，不改动有效值。
is_blank() { [ -z "${1//[[:space:]]/}" ]; }
if is_blank "${DEPLOY_AUTH_PASSWORD}"; then
  if is_blank "${DEPLOY_AUTH_USERNAME}"; then
    ANONYMOUS_PULL=1
  else
    echo "[ERROR] 仓库凭据只配了一半：DEPLOY_AUTH_PASSWORD 为空或纯空白，已中止部署" >&2
    exit 1
  fi
elif is_blank "${DEPLOY_AUTH_USERNAME}"; then
  echo "[ERROR] 仓库凭据只配了一半：DEPLOY_AUTH_USERNAME 为空或纯空白，已中止部署" >&2
  exit 1
fi

TAG="${IMAGE_TAG##*:}"
IMAGE_NAME="${IMAGE_TAG%:*}"
# 正式调用固定由 Docker 分配。非正式调用保留已有显式参数。
if [[ ${PRODUCTION_REQUEST:-} == true ]]; then
  unset DEPLOY_AUTH_EMAIL DEPLOY_NETWORK_GATEWAY DEPLOY_WEB_VUE_IP_ADDRESS
fi
unset SUBNET
if [[ -n ${DEPLOY_NETWORK_GATEWAY:-} ]]; then
  export SUBNET="${DEPLOY_NETWORK_GATEWAY%.*}.0"
fi

# jq 把纯空白输入和连续多个值都当作合法输入，所以要求恰好是一个 JSON 对象。
is_single_object() { printf '%s' "$1" | jq -e -s 'length == 1 and (.[0] | type) == "object"' > /dev/null 2>&1; }

for name in DEPLOY_WEB_VUE_PORTS DEPLOY_WEB_VUE_VOLUMES DEPLOY_WEB_VUE_ENVIRONMENTS; do
  if ! is_single_object "${!name}"; then
    echo "[ERROR] ${name} 必须是单个 JSON 对象" >&2
    exit 1
  fi
  export "${name}"
done

# 请求体组装：值全部取自 jq 自己的环境，不经过命令行参数。
export TAG IMAGE_NAME
BODY="$(
  jq -n '{
  "ImageName": $ENV.IMAGE_NAME,
  "Tag": $ENV.TAG,
  "IsRecreate": true,
  Auth: ({
    "Username": $ENV.DEPLOY_AUTH_USERNAME,
    "Password": $ENV.DEPLOY_AUTH_PASSWORD,
    Registry: $ENV.DEPLOY_AUTH_REGISTRY
  } + (if ($ENV.DEPLOY_AUTH_EMAIL // "") != "" then {Email: $ENV.DEPLOY_AUTH_EMAIL} else {} end)),
  NetworkConfig: ({
    Name: $ENV.DEPLOY_NETWORK_NAME,
    IsRecreate: false
  } + (if $ENV.SUBNET then {Subnet: $ENV.SUBNET, Gateway: $ENV.DEPLOY_NETWORK_GATEWAY} else {} end)
    + (if ($ENV.DEPLOY_WEB_VUE_IP_ADDRESS // "") != "" then {IpAddress: $ENV.DEPLOY_WEB_VUE_IP_ADDRESS} else {} end)),
  "ContainerName": $ENV.DEPLOY_WEB_VUE_CONTAINER_NAME,
  "ports": ($ENV.DEPLOY_WEB_VUE_PORTS | fromjson),
  "volumes": ($ENV.DEPLOY_WEB_VUE_VOLUMES | fromjson),
  "environments": ($ENV.DEPLOY_WEB_VUE_ENVIRONMENTS | fromjson)
}' 2>/dev/null   # jq 自己的报错不进日志，失败由下面统一提示
)" || { echo "[ERROR] 请求体组装失败，已中止部署" >&2; exit 1; }

# 组装结果必须恰好是一个完整 JSON 对象，否则不发请求。
if ! is_single_object "${BODY}"; then
  echo "[ERROR] 请求体不是单个 JSON 对象，已中止部署" >&2
  exit 1
fi

echo "[DEPLOY] 部署 ${SERVICE}"
[ "${ANONYMOUS_PULL:-0}" = 1 ] && echo "[DEPLOY] 未配置仓库凭据，按匿名拉取"

# curl 配置文件里双引号字符串的反斜杠转义。
curl_config_quote() { local s="$1"; s="${s//\\/\\\\}"; s="${s//\"/\\\"}"; printf '%s' "${s}"; }

# 正式请求忽略用户 curl 配置，禁止跟随重定向和转交凭据。
request_options=()
if [[ ${PRODUCTION_REQUEST:-} == true ]]; then
  request_options=(-q --no-location --max-redirs 0 --noproxy '*')
fi
HTTP_CODE=$(
  printf '%s' "${BODY}" \
    | curl ${request_options[@]+"${request_options[@]}"} -s --max-time 180 -o /dev/null -w "%{http_code}" \
        --config <(printf '%s\n' "url = \"$(curl_config_quote "${DEPLOY_API_URL}")\"" \
                             "header = \"Authorization: Bearer $(curl_config_quote "${DEPLOY_API_KEY}")\"") \
        -X POST -H "Content-Type: application/json; charset=UTF-8" --data-binary @-
)

echo "[DEPLOY] HTTP ${HTTP_CODE}"

if [ "${HTTP_CODE}" -ge 200 ] && [ "${HTTP_CODE}" -lt 300 ]; then
  echo "[DEPLOY] ${SERVICE} 部署成功"
else
  echo "[DEPLOY] ${SERVICE} 部署失败 (HTTP ${HTTP_CODE})" >&2
  exit 1
fi
