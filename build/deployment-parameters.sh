#!/usr/bin/env bash
# 仅通过标准输入解析字符串映射。流模式在合并对象前检查重复键。
map_deployment_object() {
  local source=$1 target=$2 value normalized
  value=${!source:-}
  normalized=$(printf '%s' "$value" | jq --stream -esc '
    if . == [[[],{}]] then {}
    else
      select(length >= 2 and (last | length == 1)) |
      .[:-1] |
      select(all(length == 2 and (.[0] | length == 1) and
        (.[0][0] | type == "string" and length > 0) and (.[1] | type == "string"))) |
      map({key: .[0][0], value: .[1]}) |
      select(length == (unique_by(.key) | length)) | from_entries
    end' 2>/dev/null) || {
      echo "参数校验失败：${source} 必须是单个 JSON 对象，键非空且唯一，值为字符串" >&2
      return 1
    }
  if [[ $source == *_PORTS ]]; then
    printf '%s' "$normalized" | jq -e '
      def port: test("^[1-9][0-9]{0,4}\\z") and (tonumber <= 65535);
      to_entries | all((.key | port) and (.value | port))' >/dev/null 2>&1 || {
        echo "参数校验失败：${source} 端口须为 1 至 65535 的十进制数字字符串" >&2
        return 1
      }
  fi
  export "$target=$normalized"
}

# curl 配置与 Bearer 请求头必须单行，不能通过删除字符来修复输入。
valid_deployment_token() {
  [[ -n $1 && ! $1 =~ [[:space:][:cntrl:]] ]]
}

# Docker.Admin 的网络接口在纯 IPv4 网络地址后追加 /24，正式配置只校验，不推算。
valid_production_network() {
  jq -ne '
    def address: select(type == "string" and test("^(0|[1-9][0-9]{0,2})([.](0|[1-9][0-9]{0,2})){3}\\z"))
      | split(".") | map(tonumber) | select(all(. <= 255));
    (env.DEPLOY_NETWORK_SUBNET | address) as $subnet |
    (env.DEPLOY_NETWORK_GATEWAY | address) as $gateway |
    $subnet[0] > 0 and $subnet[0] != 127 and $subnet[0] < 224 and
    $subnet[3] == 0 and $gateway[:3] == $subnet[:3] and $gateway[3] > 0 and $gateway[3] < 255
  ' >/dev/null 2>&1
}

prepare_deployment_network() {
  unset SUBNET
  if [[ ${DEPLOY_REQUEST:-} == true ]]; then
    valid_production_network || { echo '[ERROR] DEPLOY_NETWORK_SUBNET 或 DEPLOY_NETWORK_GATEWAY 无效' >&2; return 1; }
    unset DEPLOY_AUTH_EMAIL "$1"
    export SUBNET="$DEPLOY_NETWORK_SUBNET"
  elif [[ -n ${DEPLOY_NETWORK_GATEWAY:-} ]]; then
    # 仅保留演示及旧显式调用的网关处理方式。
    export SUBNET="${DEPLOY_NETWORK_GATEWAY%.*}.0"
  fi
}

check_request_parameters() {
  local field value
  if ! valid_deployment_token "${DEPLOY_API_KEY:-}"; then
    echo '[ERROR] DEPLOY_API_KEY 用于 HTTP 请求头，不能为空或含空白、控制字符' >&2
    return 1
  fi
  for field in DEPLOY_API_URL DEPLOY_NETWORK_NAME "$1"; do
    value=${!field:-}
    if [[ $value == *$'\r'* || $value == *$'\n'* ]]; then
      echo "[ERROR] ${field} 地址或 Docker 名称不能包含换行" >&2
      return 1
    fi
  done
}

# 正式请求的原始响应只经管道传递，curl 错误文本可能含地址，按退出码记录原因。
production_request() {
  local logger correlation user_agent content_type='application/json; charset=UTF-8'
  logger="$(dirname "${BASH_SOURCE[0]}")/deployment-log.mjs"
  correlation="${CNB_COMMIT:-local}-$SERVICE-$$-$RANDOM"
  if [[ ${DEPLOY_LOG_CHANNEL:-} != true ]]; then exec 4>&2; fi
  user_agent=$(command curl -q --version 2>/dev/null | sed -n '1s/^curl \([^ ]*\).*/curl\/\1/p') || user_agent=''
  printf '%s' "$BODY" | node "$logger" request "$SERVICE" "$correlation" "$content_type" "${user_agent:-[无法读取 curl 版本]}" 2>/dev/null || {
    echo '[DEPLOY] 请求日志处理失败，未发送' >&4
    return 1
  }
  {
    local code=0
    printf '%s' "$BODY" |
      curl -q --no-location --max-redirs 0 --noproxy '*' -s --max-time 180 -i -w '\n%{http_code} %{time_total}' \
        --config <(printf '%s\n' "url = \"$(curl_config_quote "$DEPLOY_API_URL")\"" \
                                 "header = \"Authorization: Bearer $(curl_config_quote "$DEPLOY_API_KEY")\"") \
        -X POST -H "Content-Type: $content_type" --data-binary @- 2>/dev/null || code=$?
    printf '\n%d' "$code"
  } | node "$logger" response "$SERVICE" "$correlation" 2>/dev/null
}
