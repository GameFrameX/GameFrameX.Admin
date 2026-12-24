#!/usr/bin/env bash
# 无网络测试。用 shell 函数替代所有外部边界，在子 shell 内执行真实请求组装。
set -euo pipefail
unset BASH_ENV
export CNB_REPO_SLUG=GameFrameX/GameFrameX.Admin CNB_BRANCH=main CNB_DEFAULT_BRANCH=main
export CNB_EVENT=web_trigger_admin_production CNB_BUILD_USER=AlianBlank CNB_BUILD_USER_ID=123
export CNB_COMMIT=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa CNB_DOCKER_REGISTRY=docker.cnb.cool
export CNB_BRANCH_SHA=$CNB_COMMIT CNB_IS_RETRY=false
export PRODUCTION_OPERATOR_ID=123
export PRODUCTION_API_URL=https://production.invalid/createAndStart PRODUCTION_API_KEY=private-marker
export PRODUCTION_AUTH_USERNAME=reader PRODUCTION_AUTH_PASSWORD=private-marker PRODUCTION_AUTH_EMAIL=test@example.invalid
export PRODUCTION_NETWORK_NAME=production-test PRODUCTION_NETWORK_GATEWAY=10.9.0.1
number=1
for name in WEB CLIENT HUB WEB_VUE; do
  number=$((number+1))
  export "PRODUCTION_${name}_CONTAINER_NAME=production-$name" "PRODUCTION_${name}_IP_ADDRESS=10.9.0.$number"
  export "PRODUCTION_${name}_PORTS={}" "PRODUCTION_${name}_VOLUMES={}"
  export "PRODUCTION_${name}_ENVIRONMENTS="'{"DBTYPE":"PostgreSQL","CONNECTIONSTRING":"fixture","GAMEFRAMEX_SECRET_ENCRYPTION_KEY":"fixture"}'
done
export PRODUCTION_WEB_VUE_ENVIRONMENTS='{"VITE_API_URL":"https://production.invalid"}'

git() {
  case "$1" in
    rev-parse) echo "${CHECKOUT_HEAD:-$CNB_COMMIT}" ;;
    ls-remote)
      [[ $* == *"refs/heads/main refs/tags/main" ]] || exit 95
      if [[ ${SAME_NAME_TAG:-} == true ]]; then printf '%s\trefs/tags/main\n' "$CNB_COMMIT"; fi
      printf '%s\trefs/heads/main\n' "${REMOTE_HEAD:-$CNB_COMMIT}" ;;
    *) exit 99 ;;
  esac
}
docker() {
  case "$1" in
    build) echo "mock-build $5" ;;
    push)
      echo "mock-push $2"
      if [[ ${ADVANCE_MAIN:-} == true ]]; then REMOTE_HEAD=old; fi ;;
    *) exit 94 ;;
  esac
  [[ $* == *"docker.cnb.cool/gameframex/gameframex.admin/production/"*":$CNB_COMMIT"* ]] || exit 98
  [[ ${FAIL_PUSH:-} != true ]] || exit 97
}
curl() {
  echo "mock-request $IMAGE_TAG" >&2
  jq -e '(.ImageName + ":" + .Tag) == env.IMAGE_TAG and .Tag == env.CNB_COMMIT and .Auth.Password == "private-marker" and (.ContainerName | startswith("production-"))' >/dev/null || exit 96
  echo 200
}
bash() { (source "$1"); }
# 真实脚本未批准时，即使环境尝试注入摘要也必须失败。
deployment_endpoint_digest=d5016848943f74979aac5f4fb019c1674aa3ba770618053d63728e3b264f49fe
frontend_endpoint_digest=d2b81e0e5213d2ae8cb347d551377cae09702116242b58296a9d07fcb4c8ee0e
export deployment_endpoint_digest frontend_endpoint_digest
assert_rejection() {
  [[ $1 == *校验失败* && $1 != *mock-* && $1 != *private-marker* && $1 != *.invalid* ]]
}
if output=$(source build/production.sh release 2>&1); then exit 1; fi
assert_rejection "$output"
[[ $output == *端点未审批* ]]

# 只在测试进程中替换两条常量声明，生产代码无测试开关。
fixture_script=$(sed -e "s/^readonly deployment_endpoint_digest=.*/readonly deployment_endpoint_digest=$deployment_endpoint_digest/" \
               -e "s/^readonly frontend_endpoint_digest=.*/readonly frontend_endpoint_digest=$frontend_endpoint_digest/" build/production.sh)
run_case() { (eval "$fixture_script"); }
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
        grep -Fxq "mock-$operation docker.cnb.cool/gameframex/gameframex.admin/production/$service:$CNB_COMMIT" <<<"$output"
      done
    done
  fi
  case $action in
    validate) [[ -z $output ]] ;;
    build) [[ $(grep -c mock-build <<<"$output") == 4 ]] ;;
    release) [[ $(grep -c mock-push <<<"$output") == 4 && $(grep -c mock-request <<<"$output") == 4 ]] ;;
  esac
done
overrides=(
  CNB_IS_RETRY= CNB_IS_RETRY=1 CNB_IS_RETRY=unknown CNB_IS_RETRY=' ' CNB_IS_RETRY=False
  PRODUCTION_API_URL=https://demo.invalid/path PRODUCTION_API_URL=https://production.invalid/other
  PRODUCTION_API_URL=https://production.invalid:443/createAndStart
  PRODUCTION_API_URL=https://production.invalid/createAndStart/
  PRODUCTION_WEB_VUE_ENVIRONMENTS='{"VITE_API_URL":"https://demo.invalid"}'
  PRODUCTION_WEB_VUE_ENVIRONMENTS='{"VITE_API_URL":"https://production.invalid\\n"}'
  PRODUCTION_WEB_IP_ADDRESS=10.9.0.1 PRODUCTION_CLIENT_IP_ADDRESS=10.10.0.1
  PRODUCTION_CLIENT_CONTAINER_NAME=production-WEB
  CNB_EVENT=push CNB_EVENT=tag_push CNB_EVENT=pull_request CNB_BRANCH=main-test
  CNB_REPO_SLUG=fork/admin CNB_BUILD_USER=someone CNB_BUILD_USER_ID=456 CNB_IS_RETRY=true CNB_BRANCH_SHA=old
  SAME_NAME_TAG=true REMOTE_HEAD=old PRODUCTION_AUTH_PASSWORD=' '
  PRODUCTION_WEB_VUE_PORTS='{}{}' PRODUCTION_WEB_VUE_ENVIRONMENTS='{}'
  PRODUCTION_API_URL=http://production.invalid/path PRODUCTION_NETWORK_NAME=demo PRODUCTION_HUB_ENVIRONMENTS='{}'
)
for parameter in PRODUCTION_{OPERATOR_ID,API_URL,API_KEY,AUTH_USERNAME,AUTH_PASSWORD,AUTH_EMAIL,NETWORK_NAME,NETWORK_GATEWAY} \
                 PRODUCTION_{WEB,CLIENT,HUB,WEB_VUE}_{CONTAINER_NAME,IP_ADDRESS,PORTS,VOLUMES,ENVIRONMENTS}; do
  overrides+=("$parameter=")
done
for override in "${overrides[@]}"; do
  if output=$(export "$override"; run_case release 2>&1); then echo "意外放行 ${override%%=*}"; exit 1; fi
  assert_rejection "$output"
done
if output=$(ADVANCE_MAIN=true run_case release 2>&1); then exit 1; fi
[[ $(grep -c mock-push <<<"$output") == 4 && $output == *主分支已变化* && $output != *mock-request* ]]
if output=$(FAIL_PUSH=true run_case release 2>&1); then exit 1; fi
[[ $(grep -c mock-push <<<"$output") == 1 && $output != *mock-request* ]]
# 用只读演示配置替代容器文件，单独截取配置内容和日志，不启动 nginx。
python3 - <<'PY'
from pathlib import Path
import subprocess
script = Path("build/entrypoint.sh").read_text()
script = script.replace('  sed -n ', """  printf '%s' '{"VITE_API_URL":"https://default.invalid"}' | sed -n """)
script = script.replace(' "$CONFIG_FILE" | head', ' | head')
script = script.replace('cat > "$CONFIG_FILE"', 'cat >&3').replace("exec nginx -g 'daemon off;'", "")
for address in ("", "https://override.invalid"):
    result = subprocess.run(["sh", "-c", "exec 3>&1 1>&2\n" + script],
                            env={"VITE_API_URL": address}, capture_output=True, text=True, check=True)
    assert '"VITE_API_URL": "' + (address or "https://default.invalid") + '"' in result.stdout
    assert ".invalid" not in result.stderr and "VITE_API_URL" not in result.stderr
PY

ruby -EUTF-8 -ryaml - <<'RUBY'
# encoding: UTF-8
buttons = YAML.load_file('.cnb/web_trigger.yml')
pipeline = YAML.load_file('.cnb.yml')
event = 'web_trigger_admin_production'
raise unless buttons.keys == ['branch'] && buttons['branch'].length == 1
branch = buttons['branch'].first
raise unless branch.keys.sort == %w[buttons reg] && branch['reg'] == '^main$' && branch['buttons'].length == 1
button = branch['buttons'].first
raise unless button.keys.sort == %w[description event name permissions]
raise unless button['name'] == '部署正式环境' && button['permissions'] == {'roles' => ['owner']}
raise unless button['event'] == event && pipeline.keys == ['main'] && pipeline['main'].keys == [event]
jobs = pipeline['main'][event]
raise unless jobs.length == 1
stages = jobs.first.fetch('stages')
source = 'https://cnb.cool/GameFrameX/GameFrameX.Admin.Production.Secrets/-/blob/main/production.yml'
raise unless stages.map { |stage| stage['imports'] } == [nil, source, nil, source]
raise unless stages.drop(1).map { |stage| stage['script'] } == %w[validate build release].map { |action| "bash build/production.sh #{action}" }
puts 'PASS 代码 → main → 部署正式环境 → web_trigger_admin_production，仅 Owner，无参数'
RUBY
echo 'PASS：四服务离线测试、授权、端点、重跑、入口日志及演示默认值'
