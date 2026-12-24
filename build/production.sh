#!/usr/bin/env bash
set +x
set -euo pipefail

reject() { echo "正式部署校验失败：$1" >&2; exit 1; }
services=(web-api client-api hub-api web-vue)
registry=docker.cnb.cool
repository=GameFrameX/GameFrameX.Admin

check_source() {
  [[ ${CNB_REPO_SLUG:-} == "$repository" && ${CNB_BRANCH:-} == main &&
     ${CNB_DEFAULT_BRANCH:-} == main && ${CNB_EVENT:-} == web_trigger_admin_production &&
     ${CNB_BUILD_USER:-} == AlianBlank && ${CNB_BUILD_USER_ID:-} =~ ^[1-9][0-9]*$ &&
     ${CNB_COMMIT:-} =~ ^[0-9a-f]{40}$ && ${CNB_BRANCH_SHA:-} == "$CNB_COMMIT" &&
     ${CNB_DOCKER_REGISTRY:-} == "$registry" ]] || reject 来源或操作员
  case ${CNB_IS_RETRY:-} in false|0) ;; *) reject 重跑或状态不明 ;; esac
  [[ $(git rev-parse HEAD) == "$CNB_COMMIT" ]] || reject 工作区版本
}

check_head() {
  local remote
  remote=$(GIT_TERMINAL_PROMPT=0 git ls-remote --exit-code "https://cnb.cool/$repository.git" refs/heads/main refs/tags/main 2>/dev/null) || reject 查询主分支
  [[ $remote == "$CNB_COMMIT"$'\t'refs/heads/main ]] || reject 主分支已变化或存在同名标签
}

map_parameter() {
  local source="PRODUCTION_$1" target="DEPLOY_$1" value
  value=${!source:-}
  [[ $value =~ [^[:space:]] && $value != *$'\r'* && $value != *$'\n'* ]] || reject "$source"
  export "$target=$value"
}

# 仅经独立复核后在受保护主分支固定完整地址摘要。空值禁用，禁止由 imports 指定。
readonly deployment_endpoint_digest=''
readonly frontend_endpoint_digest=''

check_endpoint() {
  local digest
  [[ $2 =~ ^[0-9a-f]{64}$ ]] || reject 端点未审批
  digest=$(printf '%s' "$1" | sha256sum) || reject 端点摘要
  [[ ${digest%% *} == "$2" ]] || reject 端点不匹配
}

check_configuration() {
  [[ ${PRODUCTION_OPERATOR_ID:-} == "$CNB_BUILD_USER_ID" ]] || reject 未授权操作员
  local parameter service field variable
  local -a addresses=() containers=()
  export DEPLOY_AUTH_REGISTRY="$registry"
  for parameter in API_URL API_KEY AUTH_USERNAME AUTH_PASSWORD AUTH_EMAIL NETWORK_NAME NETWORK_GATEWAY; do
    map_parameter "$parameter"
  done
  [[ $DEPLOY_API_URL =~ ^https://[A-Za-z0-9.-]+(:[0-9]+)?/[A-Za-z0-9_./-]+$ &&
     $DEPLOY_NETWORK_NAME == production-* ]] || reject 正式部署地址或网络
  check_endpoint "$DEPLOY_API_URL" "$deployment_endpoint_digest"
  for service in WEB CLIENT HUB WEB_VUE; do
    for field in CONTAINER_NAME IP_ADDRESS PORTS VOLUMES ENVIRONMENTS; do
      map_parameter "${service}_$field"
    done
    variable="DEPLOY_${service}_CONTAINER_NAME"
    [[ ${!variable} == production-* ]] || reject "$variable"
    containers+=("${!variable}")
    variable="DEPLOY_${service}_IP_ADDRESS"
    addresses+=("${!variable}")
    for field in PORTS VOLUMES ENVIRONMENTS; do
      variable="DEPLOY_${service}_$field"
      jq -es 'length == 1 and (.[0] | type == "object")' <<<"${!variable}" >/dev/null 2>&1 || reject "$variable"
    done
    if [[ $service == WEB_VUE ]]; then
      jq -e '.VITE_API_URL | strings | select(test("[[:cntrl:]]") | not) | test("^https://[A-Za-z0-9.-]+(:[0-9]+)?(/[A-Za-z0-9_./-]*)?$")' <<<"$DEPLOY_WEB_VUE_ENVIRONMENTS" >/dev/null 2>&1 || reject 前端接口
      check_endpoint "$(jq -r '.VITE_API_URL' <<<"$DEPLOY_WEB_VUE_ENVIRONMENTS")" "$frontend_endpoint_digest"
    else
      variable="DEPLOY_${service}_ENVIRONMENTS"
      jq -e '.DBTYPE == "PostgreSQL" and ([.CONNECTIONSTRING,.GAMEFRAMEX_SECRET_ENCRYPTION_KEY] | all(type == "string" and test("[^[:space:]]")))' <<<"${!variable}" >/dev/null 2>&1 || reject "$variable"
    fi
  done
  printf '%s\n' "${containers[@]}" | jq -Res 'split("\n")[:-1] | unique | length == 4' >/dev/null || reject 重复容器
  printf '%s\n' "$DEPLOY_NETWORK_GATEWAY" "${addresses[@]}" | jq -Res '
    split("\n")[:-1] | map(split(".")) |
    all(length == 4 and all(test("^(0|[1-9][0-9]{0,2})$") and tonumber < 256)
        and (last | tonumber | . > 0 and . < 255)) and
    (unique | length == 5) and (map(.[0:3]) | unique | length == 1)
  ' >/dev/null 2>&1 || reject 网络地址
  jq -ne '[env.DEPLOY_WEB_ENVIRONMENTS, env.DEPLOY_CLIENT_ENVIRONMENTS, env.DEPLOY_HUB_ENVIRONMENTS]
    | map(fromjson | .GAMEFRAMEX_SECRET_ENCRYPTION_KEY) | unique | length == 1' >/dev/null 2>&1 || reject 加密密钥不一致
}

image_name() { printf '%s/gameframex/gameframex.admin/production/%s:%s' "$registry" "$1" "$CNB_COMMIT"; }

# 只使用本次按钮事件的只读提交，不跟随构建期间的新提交。
check_source
readonly CNB_COMMIT
case ${1:-} in
  validate) check_configuration; check_head ;;
  build)
    check_head
    echo "正式镜像构建版本 $CNB_COMMIT"
    for service in "${services[@]}"; do
      context=GameFrameX.Admin.Unified.Api
      dockerfile="$context/Dockerfile.$service"
      if [[ $service == web-vue ]]; then
        context=.
        dockerfile=GameFrameX.Admin.Unified.Vue/Dockerfile
      fi
      docker build -f "$dockerfile" -t "$(image_name "$service")" "$context"
    done ;;
  release)
    check_configuration
    check_head
    echo "正式镜像发布版本 $CNB_COMMIT"
    for service in "${services[@]}"; do
      docker push "$(image_name "$service")"
    done
    check_head
    for service in "${services[@]}"; do
      export IMAGE_TAG
      IMAGE_TAG=$(image_name "$service")
      bash "build/deploy-$service.sh"
    done ;;
  *) reject 未知操作 ;;
esac
