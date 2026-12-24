#!/usr/bin/env bash
set +x
set -euo pipefail
source build/deployment-parameters.sh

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

read_main() {
  GIT_TERMINAL_PROMPT=0 timeout 15 git ls-remote --exit-code "https://cnb.cool/$repository.git" refs/heads/main refs/tags/main 2>/dev/null
}

check_head() {
  local remote
  remote=$(read_main) || reject 查询主分支
  [[ $remote == "$CNB_COMMIT"$'\t'refs/heads/main ]] || reject 主分支已变化或存在同名标签
}

map_parameter() {
  local source="PRODUCTION_$1" target="DEPLOY_$1" value
  value=${!source:-}
  [[ $value =~ [^[:space:]] ]] || reject "$source 不得为空或纯空白"
  case $1 in
    AUTH_USERNAME|AUTH_PASSWORD) ;; # JSON 字符串，保留空格、换行和转义
    API_KEY) valid_deployment_token "$value" || reject "$source 用于 HTTP 请求头，禁止空白或控制字符" ;;
    API_URL) [[ $value != *$'\r'* && $value != *$'\n'* ]] || reject "$source 地址不能包含换行" ;;
    *) [[ $value != *$'\r'* && $value != *$'\n'* ]] || reject "$source Docker 名称不能包含换行" ;;
  esac
  export "$target=$value"
}

# 仅经独立复核后在受保护主分支固定完整地址摘要。空值禁用，禁止由 imports 指定。
readonly deployment_endpoint_digest=''
# 唯一的 HTTP 例外。只核对完整原文，不能提供传输加密或响应真实性。
readonly http_deployment_endpoint_digest='09666fb1aa5ec758edc3f7a046f114416d252d432b69828e9d414ed12704dc01'
readonly frontend_endpoint_digest=''

check_endpoint() {
  local digest
  [[ $2 =~ ^[0-9a-f]{64}$ ]] || reject 端点未审批
  digest=$(printf '%s' "$1" | sha256sum) || reject 端点摘要
  [[ ${digest%% *} == "$2" ]] || reject 端点不匹配
}

# 按原文验证，不修改大小写或添加前缀。演示标记按独立名称段判断。
check_resource_name() {
  local LC_ALL=C field=$1 value=$2
  [[ $value =~ ^[A-Za-z0-9][A-Za-z0-9_.-]*$ ]] ||
    reject "$field 名称须以字母或数字开头，仅允许英文字母、数字、点、下划线和连字符"
  if [[ $value =~ (^|[_.-])[Dd][Ee][Mm][Oo]([_.-]|$) ]]; then
    reject "$field 不允许使用演示名称"
  fi
  if [[ $field == PRODUCTION_NETWORK_NAME ]]; then
    case $value in
      bridge|host|none) reject "$field 不允许使用 Docker 内置网络" ;;
    esac
  else
    [[ ${#value} -ge 2 ]] || reject "$field 容器名至少两个字符"
  fi
}

check_configuration() {
  [[ ${PRODUCTION_OPERATOR_ID:-} =~ ^[1-9][0-9]*$ ]] || reject 'PRODUCTION_OPERATOR_ID 必须是单行十进制数字 ID'
  [[ $PRODUCTION_OPERATOR_ID == "$CNB_BUILD_USER_ID" ]] || reject 'PRODUCTION_OPERATOR_ID 未授权操作员'
  local parameter service field variable
  local -a containers=()
  export DEPLOY_AUTH_REGISTRY="$registry"
  for parameter in API_URL API_KEY AUTH_USERNAME AUTH_PASSWORD NETWORK_NAME; do
    map_parameter "$parameter"
  done
  [[ $DEPLOY_API_URL =~ ^https?://[A-Za-z0-9.-]+(:[0-9]+)?/[A-Za-z0-9_./-]+$ ]] ||
    reject 'PRODUCTION_API_URL 格式错误，要求 HTTP 或 HTTPS、主机、可选数字端口和路径'
  check_resource_name PRODUCTION_NETWORK_NAME "$DEPLOY_NETWORK_NAME"
  if [[ $DEPLOY_API_URL == http://* ]]; then
    check_endpoint "$DEPLOY_API_URL" "$http_deployment_endpoint_digest"
  else
    check_endpoint "$DEPLOY_API_URL" "$deployment_endpoint_digest"
  fi
  for service in WEB CLIENT HUB WEB_VUE; do
    map_parameter "${service}_CONTAINER_NAME"
    variable="DEPLOY_${service}_CONTAINER_NAME"
    check_resource_name "PRODUCTION_${service}_CONTAINER_NAME" "${!variable}"
    containers+=("${!variable}")
    for field in PORTS VOLUMES ENVIRONMENTS; do
      map_deployment_object "PRODUCTION_${service}_$field" "DEPLOY_${service}_$field" || exit 1
    done
    if [[ $service == WEB_VUE ]]; then
      jq -e '.VITE_API_URL | strings | select(test("[[:cntrl:]]") | not) | test("^https://[A-Za-z0-9.-]+(:[0-9]+)?(/[A-Za-z0-9_./-]*)?$")' < <(printf '%s' "$DEPLOY_WEB_VUE_ENVIRONMENTS") >/dev/null 2>&1 || reject "PRODUCTION_WEB_VUE_ENVIRONMENTS 的 VITE_API_URL 必须是合法 HTTPS 地址"
      check_endpoint "$(jq -r '.VITE_API_URL' < <(printf '%s' "$DEPLOY_WEB_VUE_ENVIRONMENTS"))" "$frontend_endpoint_digest"
    else
      variable="DEPLOY_${service}_ENVIRONMENTS"
      jq -e '.DBTYPE == "PostgreSQL" and ([.CONNECTIONSTRING,.GAMEFRAMEX_SECRET_ENCRYPTION_KEY] | all(type == "string" and test("[^[:space:]]")))' < <(printf '%s' "${!variable}") >/dev/null 2>&1 || reject "PRODUCTION_${service}_ENVIRONMENTS 需要 PostgreSQL、非空 CONNECTIONSTRING 和 GAMEFRAMEX_SECRET_ENCRYPTION_KEY"
    fi
  done
  jq -ne '[env.DEPLOY_WEB_PORTS, env.DEPLOY_CLIENT_PORTS, env.DEPLOY_HUB_PORTS, env.DEPLOY_WEB_VUE_PORTS]
    | map(fromjson | keys[]) | length == (unique | length)' >/dev/null 2>&1 || reject 'PRODUCTION_*_PORTS 宿主机端口冲突'
  printf '%s\n' "${containers[@]}" | jq -Res 'split("\n")[:-1] | unique | length == 4' >/dev/null || reject 重复容器
  jq -ne '[env.DEPLOY_WEB_ENVIRONMENTS, env.DEPLOY_CLIENT_ENVIRONMENTS, env.DEPLOY_HUB_ENVIRONMENTS]
    | map(fromjson | .GAMEFRAMEX_SECRET_ENCRYPTION_KEY) | unique | length == 1' >/dev/null 2>&1 || reject 'PRODUCTION_*_ENVIRONMENTS 的 GAMEFRAMEX_SECRET_ENCRYPTION_KEY 三端不一致'
}

image_name() { printf '%s/gameframex/gameframex.admin/production/%s:%s' "$registry" "$1" "$CNB_COMMIT"; }

# 请求开始后只观察，不因分支推进切换版本或中断剩余服务。
observe_main() {
  local remote
  if ! remote=$(read_main); then
    echo "$1 后 main 查询失败，批次版本不变" >&2
  elif [[ $remote =~ ^([0-9a-f]{40})$'\t'refs/heads/main$ ]]; then
    if [[ ${BASH_REMATCH[1]} != "$CNB_COMMIT" ]]; then
      echo "$1 后 main 已推进至 ${BASH_REMATCH[1]}，批次版本不变" >&2
    fi
  else
    echo "$1 后 main 引用异常，批次版本不变" >&2
  fi
}

report_batch() {
  local index
  echo "批次 ${CNB_COMMIT}，受理不代表健康，实际状态待核查"
  for index in "${!services[@]}"; do
    echo "${services[index]} ${states[index]} 健康未核验"
  done
}

deploy_batch() {
  local index result code
  export PRODUCTION_REQUEST=true
  for index in "${!services[@]}"; do
    service=${services[index]}
    export IMAGE_TAG
    IMAGE_TAG=$(image_name "$service")
    states[index]=未知
    # 共享脚本的输出仅提取状态码，禁止透传响应、地址或成功文案。
    code=0
    result=$(bash "build/deploy-$service.sh" 2>&1) || code=$?
    if [[ $code == 0 && $result =~ \[DEPLOY\]\ HTTP\ (2[0-9]{2})$'\n' ]]; then
      states[index]="已受理 HTTP ${BASH_REMATCH[1]}"
    elif [[ $code == 28 ]]; then
      states[index]="未知 请求超时"
    elif [[ $result =~ \[DEPLOY\]\ HTTP\ ([0-9]{3})$'\n' ]]; then
      states[index]="未知 HTTP ${BASH_REMATCH[1]}"
    else
      states[index]="未知 请求失败"
    fi
    echo "$service ${states[index]}"
    observe_main "$service"
    [[ ${states[index]} == 已受理* ]] || reject 批次失败，停止后续请求，禁止自动回滚
  done
}

# 防止旧 imports 或演示变量进入正式请求子进程。
unset {PRODUCTION,DEPLOY}_{NETWORK_GATEWAY,AUTH_EMAIL,{WEB,CLIENT,HUB,WEB_VUE}_IP_ADDRESS} SUBNET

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
    states=(未发 未发 未发 未发)
    trap report_batch EXIT
    echo "正式镜像发布版本 $CNB_COMMIT"
    for service in "${services[@]}"; do
      digest=$(docker push "$(image_name "$service")" 2>/dev/null |
        awk -v tag="$CNB_COMMIT:" '$1 == tag && $2 == "digest:" {print $3}') || reject 镜像推送失败
      [[ $digest =~ ^sha256:[0-9a-f]{64}$ ]] || reject 镜像摘要无法确认
      echo "$service $digest"
    done
    check_head
    deploy_batch ;;
  *) reject 未知操作 ;;
esac
