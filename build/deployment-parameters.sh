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
