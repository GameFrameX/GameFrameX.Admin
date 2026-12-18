#!/usr/bin/env bash
set -euo pipefail

# =============================================================================
# Client-API 部署脚本
#
# 通过 HTTP POST 触发远程部署 API
# 所有配置通过环境变量传入 (由 GitHub Actions Secrets 提供)
#
# 日志约定：只输出服务名、HTTP 状态和结果。请求体、响应体、环境变量和
# 部署地址一律不打印；请求体经管道交给 curl，响应体直接丢弃，不落临时文件。
# =============================================================================

# xtrace 会把密钥和仓库凭据展开进日志，脚本一开始就关掉。
if [[ $- == *x* ]]; then
  echo "[DEPLOY] 检测到 xtrace，已关闭：跟踪输出会把密钥和仓库凭据写进日志" >&2
  set +x
fi

SERVICE="client-api"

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

TAG="${IMAGE_TAG##*:}"
IMAGE_NAME="${IMAGE_TAG%:*}"

validate_json() {
  local name="$1" value="$2"
  if ! echo "$value" | jq . > /dev/null 2>&1; then
    echo "[ERROR] ${name} 不是合法 JSON" >&2
    exit 1
  fi
}

[ -z "${DEPLOY_CLIENT_PORTS:-}" ] && DEPLOY_CLIENT_PORTS="{}"
[ -z "${DEPLOY_CLIENT_VOLUMES:-}" ] && DEPLOY_CLIENT_VOLUMES="{}"
[ -z "${DEPLOY_CLIENT_ENVIRONMENTS:-}" ] && DEPLOY_CLIENT_ENVIRONMENTS="{}"

validate_json "DEPLOY_CLIENT_PORTS" "${DEPLOY_CLIENT_PORTS}"
validate_json "DEPLOY_CLIENT_VOLUMES" "${DEPLOY_CLIENT_VOLUMES}"
validate_json "DEPLOY_CLIENT_ENVIRONMENTS" "${DEPLOY_CLIENT_ENVIRONMENTS}"

DEPLOY_CLIENT_PORTS=$(echo "${DEPLOY_CLIENT_PORTS}" | jq -c .)
DEPLOY_CLIENT_VOLUMES=$(echo "${DEPLOY_CLIENT_VOLUMES}" | jq -c .)
DEPLOY_CLIENT_ENVIRONMENTS=$(echo "${DEPLOY_CLIENT_ENVIRONMENTS}" | jq -c .)

echo "[DEPLOY] 部署 ${SERVICE}"

HTTP_CODE=$(
  jq -n \
    --arg image_name "${IMAGE_NAME}" \
    --arg tag "${TAG}" \
    --arg username "${DEPLOY_AUTH_USERNAME}" \
    --arg password "${DEPLOY_AUTH_PASSWORD}" \
    --arg registry "${DEPLOY_AUTH_REGISTRY}" \
    --arg email "${DEPLOY_AUTH_EMAIL}" \
    --arg network_name "${DEPLOY_NETWORK_NAME}" \
    --arg subnet "${DEPLOY_NETWORK_GATEWAY%.*}.0" \
    --arg gateway "${DEPLOY_NETWORK_GATEWAY}" \
    --arg ip "${DEPLOY_CLIENT_IP_ADDRESS}" \
    --arg container "${DEPLOY_CLIENT_CONTAINER_NAME}" \
    --argjson ports "${DEPLOY_CLIENT_PORTS}" \
    --argjson volumes "${DEPLOY_CLIENT_VOLUMES}" \
    --argjson environments "${DEPLOY_CLIENT_ENVIRONMENTS}" \
  '{
  ImageName: $image_name,
  Tag: $tag,
  IsRecreate: true,
  Auth: {
    Username: $username,
    Password: $password,
    Registry: $registry,
    Email: $email
  },
  NetworkConfig: {
    Name: $network_name,
    Subnet: $subnet,
    Gateway: $gateway,
    IpAddress: $ip,
    IsRecreate: false
  },
  ContainerName: $container,
  ports: $ports,
  volumes: $volumes,
  environments: $environments
}' \
  | curl -s --max-time 180 -o /dev/null -w "%{http_code}" -X POST "${DEPLOY_API_URL}" \
      -H "Authorization: Bearer ${DEPLOY_API_KEY}" \
      -H "Content-Type: application/json; charset=UTF-8" \
      -d @-
)

echo "[DEPLOY] HTTP ${HTTP_CODE}"

if [ "${HTTP_CODE}" -ge 200 ] && [ "${HTTP_CODE}" -lt 300 ]; then
  echo "[DEPLOY] ${SERVICE} 部署成功"
else
  echo "[DEPLOY] ${SERVICE} 部署失败 (HTTP ${HTTP_CODE})" >&2
  exit 1
fi
