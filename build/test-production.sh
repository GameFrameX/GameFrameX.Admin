#!/usr/bin/env bash
# 无网络测试。用 shell 函数替代所有外部边界，在子 shell 内执行真实请求组装。
set +x
set -euo pipefail
unset BASH_ENV
export CNB_REPO_SLUG=GameFrameX/GameFrameX.Admin CNB_BRANCH=main CNB_DEFAULT_BRANCH=main
export CNB_EVENT=web_trigger_admin_production CNB_BUILD_USER=AlianBlank CNB_BUILD_USER_ID=123
export CNB_COMMIT=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa CNB_DOCKER_REGISTRY=docker.cnb.cool
export CNB_BRANCH_SHA=$CNB_COMMIT CNB_IS_RETRY=false
export DEPLOY_OPERATOR_ID=123
export DEPLOY_API_URL=https://production.invalid/createAndStart DEPLOY_API_KEY=private-marker
export DEPLOY_AUTH_USERNAME=reader DEPLOY_AUTH_PASSWORD=private-marker
export DEPLOY_NETWORK_NAME=production-test
for name in WEB CLIENT HUB WEB_VUE; do
  export "DEPLOY_${name}_CONTAINER_NAME=production-$name"
  export "DEPLOY_${name}_PORTS={}" "DEPLOY_${name}_VOLUMES={}"
  export "DEPLOY_${name}_ENVIRONMENTS="'{"DBTYPE":"PostgreSQL","CONNECTIONSTRING":"fixture","GAMEFRAMEX_SECRET_ENCRYPTION_KEY":"fixture"}'
done
export DEPLOY_WEB_VUE_ENVIRONMENTS='{"VITE_API_URL":"https://production.invalid"}'

timeout() { [[ $1 == 15 && $2 == git ]] || exit 90; shift; "$@"; }
git() {
  case "$1" in
    rev-parse) echo "${CHECKOUT_HEAD:-$CNB_COMMIT}" ;;
    ls-remote)
      [[ $* == *"refs/heads/main refs/tags/main" ]] || exit 95
      if [[ ${ADVANCE_MAIN:-} == true && ${service:-} == web-vue ]] ||
         [[ -n ${ADVANCE_AFTER:-} && ${service:-} == "$ADVANCE_AFTER" && ${states[${index:-0}]:-未发} != 未发 ]]; then
        REMOTE_HEAD=bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb
      fi
      if [[ ${SAME_NAME_TAG:-} == true ]]; then printf '%s\trefs/tags/main\n' "$CNB_COMMIT"; fi
      printf '%s\trefs/heads/main\n' "${REMOTE_HEAD:-$CNB_COMMIT}" ;;
    *) exit 99 ;;
  esac
}
docker() {
  case "$1" in
    build) echo "mock-build $5" >&3 ;;
    push)
      echo "mock-push $2" >&3
      echo "$CNB_COMMIT: digest: sha256:${MOCK_DIGEST:-$CNB_COMMIT${CNB_COMMIT:0:24}} size: 123" ;;
    *) exit 94 ;;
  esac
  [[ $* == *"docker.cnb.cool/gameframex/gameframex.admin/production/"*":$CNB_COMMIT"* ]] || exit 98
  [[ ${FAIL_PUSH:-} != true ]] || exit 97
}
curl() {
  [[ -z ${DEPLOY_NETWORK_SUBNET+x} && -z ${DEPLOY_NETWORK_GATEWAY+x} && -z ${SUBNET+x} ]] || exit 89
  [[ -z ${!PRODUCTION_@} && ${DEPLOY_REQUEST:-} == true ]] || exit 90
  [[ $1 == -q && $2 == --no-location && $3 == --max-redirs && $4 == 0 && $5 == --noproxy && $6 == '*' ]] || exit 91
  shift 6
  [[ $* == '-s --max-time 180 -i -w \n%{http_code} %{time_total} --config '* ]] || exit 92
  shift 7
  local configuration
  configuration=$(cat "$1")
  [[ $configuration == "url = \"$DEPLOY_API_URL\""$'\n'"header = \"Authorization: Bearer private-marker\"" ]] || exit 93
  shift
  [[ $* == '-X POST -H Content-Type: application/json; charset=UTF-8 --data-binary @-' ]] || exit 94
  echo "mock-request $IMAGE_TAG" >&3
  jq -e '(.ImageName + ":" + .Tag) == env.IMAGE_TAG and .Tag == env.CNB_COMMIT and
    .Auth == {Username:"reader", Password:"private-marker", Registry:"docker.cnb.cool"} and
    .NetworkConfig == {Name:env.DEPLOY_NETWORK_NAME} and
    .ContainerName == ({
      "web-api":env.DEPLOY_WEB_CONTAINER_NAME, "client-api":env.DEPLOY_CLIENT_CONTAINER_NAME,
      "hub-api":env.DEPLOY_HUB_CONTAINER_NAME, "web-vue":env.DEPLOY_WEB_VUE_CONTAINER_NAME
    }[.ImageName | split("/") | last])' >/dev/null || exit 96
  local status=200
  if [[ $IMAGE_TAG == */web-api:* ]]; then status=${FIRST_RESULT:-200}; fi
  if [[ $IMAGE_TAG == */client-api:* ]]; then
    echo private-marker >&2
    status=${SECOND_RESULT:-200}
    if [[ $status == timeout ]]; then printf '\n000 180.001'; return 28; fi
  fi
  printf 'HTTP/1.1 %s result\r\nContent-Type: application/json\r\nSet-Cookie: session=hidden-cookie\r\nX-Trace: visible-trace\r\n\r\n' "$status"
  printf '%s\n%s 0.125' "${RESPONSE_BODY-}" "$status"
}
# 显式在子进程定义替身，避免依赖 Bash 对导出函数的支持。
bash() { command bash -c "$(declare -f curl)"$'\n''source "$1"' offline "$1"; }
# 真实脚本未批准时，即使环境尝试注入摘要也必须失败。
deployment_endpoint_digest=d5016848943f74979aac5f4fb019c1674aa3ba770618053d63728e3b264f49fe
export deployment_endpoint_digest
assert_rejection() {
  [[ $1 == *校验失败* && $1 != *mock-* && $1 != *private-marker* && $1 != *.invalid* ]]
}
for action in validate release; do
  if output=$(source build/production.sh "$action" 2>&1); then exit 1; fi
  assert_rejection "$output"
  [[ $output == *"DEPLOY_API_URL 端点未审批"* ]]
done

# 仅在测试进程内为虚构部署接口配置独立摘要。
fixture_script=$(sed "s/^readonly deployment_endpoint_digest=.*/readonly deployment_endpoint_digest=$deployment_endpoint_digest/" build/production.sh)
run_case() { (eval "$fixture_script") 3>&1; }
# 仅从标准输入读取，地址不进入命令参数、输出或文件。仅在显式选择私有模式时读取。
verify_http() (
  export DEPLOY_API_URL="$1"
  fixture_script=$2
  for action in validate build release; do
    output=$(run_case "$action" 2>&1) || exit 1
    [[ $output != *"$DEPLOY_API_URL"* && $output != *private-marker* ]] || exit 1
  done
  [[ $(printf '%s\n' "$output" | grep -c mock-request) == 4 ]] || exit 1
)
if [[ ${1:-} == --private-http ]]; then
  IFS= read -rs address || [[ -n ${address:-} ]]
  [[ $address == http://* ]] || exit 1
  private_script=$(cat build/production.sh)
  verify_http "$address" "$private_script"
  authority=${address#http://}
  path=/${authority#*/}
  authority=${authority%%/*}
  alternate_port=1
  if [[ $authority == *:1 ]]; then alternate_port=2; fi
  for variant in "http://${authority%%:*}:$alternate_port$path" "$address/" "${address/http:/https:}" "$address?other" "$address#other"; do
    for action in validate release; do
      if output=$(fixture_script=$private_script DEPLOY_API_URL=$variant run_case "$action" 2>&1); then exit 1; fi
      assert_rejection "$output"
      [[ $output != *"$address"* ]]
    done
  done
  echo 'PASS 私有 HTTP 原文匹配、四请求离线组装'
  exit 0
fi
sample=http://production.invalid:8123/createAndStart
sample_digest=$(printf %s "$sample" | sha256sum)
http_script=$(sed "s/^readonly http_deployment_endpoint_digest=.*/readonly http_deployment_endpoint_digest=${sample_digest%% *}/" < <(printf '%s\n' "$fixture_script"))
verify_http "$sample" "$http_script"
for variant in "$sample/" "$sample?query" "$sample#fragment" "${sample/8123/8124}" "${sample/http:/https:}" "${sample/production/demo}" "${sample/Start/start}"; do
  for action in validate release; do
    if output=$(fixture_script=$http_script DEPLOY_API_URL=$variant run_case "$action" 2>&1); then exit 1; fi
    assert_rejection "$output"
  done
done
echo 'PASS 独立 HTTP 摘要、端口、路径、协议、原文和请求配置'
for action in validate release; do
  if output=$(DEPLOY_API_URL=private-marker run_case "$action" 2>&1); then exit 1; fi
  assert_rejection "$output"
  [[ $output == *"DEPLOY_API_URL 格式错误"* ]]
  for field in DEPLOY_NETWORK_NAME DEPLOY_{WEB,CLIENT,HUB,WEB_VUE}_CONTAINER_NAME; do
    for invalid in '' ' ' ' bad' 'private-marker/' '--option' 'x;echo' 'a:b' $'a\nb' 'admin.DeMo-01'; do
      if output=$(export "$field=$invalid"; run_case "$action" 2>&1); then exit 1; fi
      assert_rejection "$output"
      [[ $output == *"$field"* ]]
    done
  done
  output=$(
    export DEPLOY_NETWORK_NAME=GameNet_42.ops DEPLOY_WEB_CONTAINER_NAME=Console_01
    export DEPLOY_CLIENT_CONTAINER_NAME=Client.api DEPLOY_HUB_CONTAINER_NAME=Hub-42
    export DEPLOY_WEB_VUE_CONTAINER_NAME=42Frontend
    export PRODUCTION_NETWORK_NAME=demo PRODUCTION_WEB_CONTAINER_NAME=demo
    run_case "$action" 2>&1
  )
  if [[ $action == release ]]; then
    [[ $(printf '%s\n' "$output" | grep -c mock-request) == 4 ]]
    [[ $output != *GameNet_42.ops* && $output != *Console_01* ]]
  fi
done
echo 'PASS 五项自定义名称原样传递、无效名和演示名拒绝、地址诊断脱敏'
for action in validate build release; do
  if output=$(unset CNB_IS_RETRY; run_case "$action" 2>&1); then exit 1; fi
  assert_rejection "$output"
  for mismatch in CNB_IS_RETRY=true CNB_COMMIT= CNB_BRANCH_SHA= CNB_BRANCH_SHA=old CHECKOUT_HEAD=old REMOTE_HEAD=old; do
    if output=$(export "$mismatch"; run_case "$action" 2>&1); then exit 1; fi
    assert_rejection "$output"
  done
done
output=$(CNB_IS_RETRY=0 run_case validate 2>&1)
[[ -z $output ]]
for action in validate build release; do
  output=$(run_case "$action" 2>&1) || { echo "失败 $action"; exit 1; }
  [[ $output != *private-marker* && $output != *.invalid* ]]
  if [[ $action != validate ]]; then
    operations=(build)
    if [[ $action == release ]]; then operations=(push request); fi
    for service in web-api client-api hub-api web-vue; do
      for operation in "${operations[@]}"; do
        grep -Fxq "mock-$operation docker.cnb.cool/gameframex/gameframex.admin/production/$service:$CNB_COMMIT" < <(printf '%s\n' "$output")
      done
    done
  fi
  case $action in
    validate) [[ -z $output ]] ;;
    build) [[ $(grep -c mock-build < <(printf '%s\n' "$output")) == 4 ]] ;;
    release) [[ $(grep -c mock-push < <(printf '%s\n' "$output")) == 4 && $(printf '%s\n' "$output" | grep -c mock-request) == 4 ]] ;;
  esac
done
overrides=(
  CNB_IS_RETRY= CNB_IS_RETRY=1 CNB_IS_RETRY=unknown CNB_IS_RETRY=' ' CNB_IS_RETRY=False
  DEPLOY_API_URL=https://demo.invalid/path DEPLOY_API_URL=https://production.invalid/other
  DEPLOY_API_URL=https://production.invalid:443/createAndStart
  DEPLOY_API_URL=https://production.invalid/createAndStart/
  DEPLOY_WEB_VUE_ENVIRONMENTS='{"VITE_API_URL":"http://production.invalid"}'
  DEPLOY_WEB_VUE_ENVIRONMENTS='{"VITE_API_URL":"https://bad..invalid"}'
  DEPLOY_WEB_VUE_ENVIRONMENTS='{"VITE_API_URL":"https://production.invalid\\n"}'
  DEPLOY_CLIENT_CONTAINER_NAME=production-WEB DEPLOY_WEB_CONTAINER_NAME=x
  DEPLOY_NETWORK_NAME=bridge DEPLOY_NETWORK_NAME=host DEPLOY_NETWORK_NAME=none
  CNB_EVENT=push CNB_EVENT=tag_push CNB_EVENT=pull_request CNB_BRANCH=main-test
  CNB_REPO_SLUG=fork/admin CNB_BUILD_USER=someone CNB_BUILD_USER_ID=456 CNB_IS_RETRY=true CNB_BRANCH_SHA=old
  SAME_NAME_TAG=true REMOTE_HEAD=old DEPLOY_AUTH_PASSWORD=' '
  DEPLOY_WEB_VUE_PORTS='{}{}' DEPLOY_WEB_VUE_ENVIRONMENTS='{}'
  DEPLOY_API_URL=http://production.invalid/path DEPLOY_NETWORK_NAME=demo DEPLOY_HUB_ENVIRONMENTS='{}'
)
parameters=(DEPLOY_{OPERATOR_ID,API_URL,API_KEY,AUTH_USERNAME,AUTH_PASSWORD,NETWORK_NAME}
            DEPLOY_{WEB,CLIENT,HUB,WEB_VUE}_{CONTAINER_NAME,PORTS,VOLUMES,ENVIRONMENTS})
for action in validate release; do
  # 即使旧字段全部有效，任何新字段缺失也必须在推送前失败。
  for missing in all "${parameters[@]}"; do
    if output=$(
      for parameter in "${parameters[@]}"; do
        export "PRODUCTION_${parameter#DEPLOY_}=${!parameter}"
        if [[ $missing == all || $missing == "$parameter" ]]; then unset "$parameter"; fi
      done
      run_case "$action" 2>&1
    ); then exit 1; fi
    assert_rejection "$output"
    [[ $output == *"DEPLOY_"* && $output != *"PRODUCTION_"* ]]
  done
done
output=$(
  for parameter in "${parameters[@]}"; do export "PRODUCTION_${parameter#DEPLOY_}=demo"; done
  export DEPLOY_AUTH_REGISTRY=demo.invalid DEPLOY_REQUEST=false SUBNET=10.8.0.0
  export DEPLOY_NETWORK_SUBNET=private-marker/16 DEPLOY_NETWORK_GATEWAY=private-marker
  run_case validate 2>&1 || exit 1
  export DEPLOY_AUTH_EMAIL=demo@example.invalid DEPLOY_{WEB,CLIENT,HUB,WEB_VUE}_IP_ADDRESS=10.8.0.2
  export IMAGE_TAG=demo.invalid/demo:demo TAG=demo IMAGE_NAME=demo
  run_case release 2>&1
)
[[ $(printf '%s\n' "$output" | grep -c mock-request) == 4 && $output != *private-marker* && $output != *.invalid* ]]
echo 'PASS 22 项正式字段逐一缺失、仅旧配置拒绝、旧值冲突与演示参数隔离'
for parameter in "${parameters[@]}"; do
  overrides+=("$parameter=")
done
for override in "${overrides[@]}"; do
  if output=$(export "$override"; run_case release 2>&1); then echo "意外放行 ${override%%=*}"; exit 1; fi
  assert_rejection "$output"
done
if output=$(ADVANCE_MAIN=true run_case release 2>&1); then exit 1; fi
[[ $(grep -c mock-push < <(printf '%s\n' "$output")) == 4 && $output == *主分支已变化* && $output != *mock-request* ]]
if output=$(FAIL_PUSH=true run_case release 2>&1); then exit 1; fi
[[ $(grep -c mock-push < <(printf '%s\n' "$output")) == 1 && $output != *mock-request* ]]
if output=$(MOCK_DIGEST=bad run_case release 2>&1); then exit 1; fi
[[ $output == *镜像摘要无法确认* && $output != *mock-request* ]]
for point in web-api web-vue; do
  output=$(ADVANCE_AFTER=$point run_case release 2>&1)
  [[ $output == *"$point 后 main 已推进至"* && $(printf '%s\n' "$output" | grep -c mock-request) == 4 ]]
  [[ $(grep -c '已受理 HTTP 200 健康未核验' < <(printf '%s\n' "$output")) == 4 && $(grep -c ' sha256:' < <(printf '%s\n' "$output")) == 4 ]]
  [[ $output != *部署成功* && $output != *private-marker* ]]
done
if output=$(FIRST_RESULT=400 run_case release 2>&1); then exit 1; fi
[[ $(printf '%s\n' "$output" | grep -c mock-push) == 4 && $(printf '%s\n' "$output" | grep -c mock-request) == 1 ]]
[[ $output == *"web-api 未知 HTTP 400"* && $(printf '%s\n' "$output" | grep -c '未发 健康未核验') == 3 ]]
echo 'PASS 首次请求 400 后停止，其余三个未发'
for failure in 400 500 timeout 301 302 303 307 308; do
  if output=$(fixture_script=$http_script DEPLOY_API_URL=$sample SECOND_RESULT=$failure ADVANCE_AFTER=client-api run_case release 2>&1); then exit 1; fi
  [[ $output == *批次失败* && $output == *"client-api 后 main 已推进至"* && $(printf '%s\n' "$output" | grep -c mock-request) == 2 ]]
  [[ $output == *"web-api 已受理 HTTP 200 健康未核验"* && $output == *"client-api 未知"* ]]
  [[ $output == *"hub-api 未发 健康未核验"* && $output == *"web-vue 未发 健康未核验"* ]]
  [[ $output != *private-marker* && $output != *.invalid* && $output != *部署成功* ]]
  if [[ $failure == timeout ]]; then [[ $output == *请求超时* ]]; else [[ $output == *"未知 HTTP $failure"* ]]; fi
done
echo 'PASS 首次前拒绝推进、批中及末次后观察、摘要、第二请求 500 和超时四服务核查清单'
# 复现 Python 启动 Bash 时的区域设置。直接检查子进程退出码及原始输出。
python3 -B build/test-deployment-log.py
python3 -B build/test-production-process.py
ruby -EUTF-8 build/test-production-pipeline.rb
echo 'PASS：四服务离线测试、授权、端点、重跑、入口日志及演示默认值'
