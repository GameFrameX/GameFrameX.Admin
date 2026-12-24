#!/usr/bin/env bash
# 无网络测试。用 shell 函数替代所有外部边界，在子 shell 内执行真实请求组装。
set +x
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
    build) echo "mock-build $5" ;;
    push)
      echo "mock-push $2" >&3
      echo "$CNB_COMMIT: digest: sha256:${MOCK_DIGEST:-$CNB_COMMIT${CNB_COMMIT:0:24}} size: 123" ;;
    *) exit 94 ;;
  esac
  [[ $* == *"docker.cnb.cool/gameframex/gameframex.admin/production/"*":$CNB_COMMIT"* ]] || exit 98
  [[ ${FAIL_PUSH:-} != true ]] || exit 97
}
curl() {
  [[ $1 == -q && $2 == --no-location && $3 == --max-redirs && $4 == 0 && $5 == --noproxy && $6 == '*' ]] || exit 91
  shift 6
  [[ $* == '-s --max-time 180 -o /dev/null -w %{http_code} --config '* ]] || exit 92
  shift 8
  local configuration
  configuration=$(cat "$1")
  [[ $configuration == "url = \"$PRODUCTION_API_URL\""$'\n'"header = \"Authorization: Bearer private-marker\"" ]] || exit 93
  shift
  [[ $* == '-X POST -H Content-Type: application/json; charset=UTF-8 --data-binary @-' ]] || exit 94
  echo "mock-request $IMAGE_TAG" >&3
  jq -e '(.ImageName + ":" + .Tag) == env.IMAGE_TAG and .Tag == env.CNB_COMMIT and .Auth.Password == "private-marker" and (.ContainerName | startswith("production-"))' >/dev/null || exit 96
  if [[ $IMAGE_TAG == */client-api:* ]]; then
    echo private-marker >&2
    if [[ ${SECOND_RESULT:-} == timeout ]]; then return 28; fi
    echo "${SECOND_RESULT:-200}"
  else
    echo 200
  fi
}
# 显式在子进程定义替身，避免依赖 Bash 对导出函数的支持。
bash() { command bash -c "$(declare -f curl)"$'\n''source "$1"' offline "$1"; }
# 真实脚本未批准时，即使环境尝试注入摘要也必须失败。
deployment_endpoint_digest=d5016848943f74979aac5f4fb019c1674aa3ba770618053d63728e3b264f49fe
frontend_endpoint_digest=d2b81e0e5213d2ae8cb347d551377cae09702116242b58296a9d07fcb4c8ee0e
export deployment_endpoint_digest frontend_endpoint_digest
assert_rejection() {
  [[ $1 == *校验失败* && $1 != *mock-* && $1 != *private-marker* && $1 != *.invalid* ]]
}
if output=$(source build/production.sh release 2>&1); then exit 1; fi
assert_rejection "$output"
[[ $output == *端点不匹配* ]]

# 只在测试进程中替换两条常量声明，生产代码无测试开关。
fixture_script=$(sed -e "s/^readonly deployment_endpoint_digest=.*/readonly deployment_endpoint_digest=$deployment_endpoint_digest/" \
               -e "s/^readonly frontend_endpoint_digest=.*/readonly frontend_endpoint_digest=$frontend_endpoint_digest/" build/production.sh)
run_case() { (eval "$fixture_script") 3>&1; }
# 仅从标准输入读取，地址不进入命令参数、输出或文件。仅替换前端测试摘要。
verify_http() (
  export PRODUCTION_API_URL="$1"
  fixture_script=$2
  for action in validate build release; do
    output=$(run_case "$action" 2>&1) || exit 1
    [[ $output != *"$PRODUCTION_API_URL"* && $output != *private-marker* ]] || exit 1
  done
  [[ $(printf '%s\n' "$output" | grep -c mock-request) == 4 ]] || exit 1
  if output=$(source build/production.sh release 2>&1); then exit 1; fi
  assert_rejection "$output" || exit 1
)
if [[ ${1:-} == --private-http ]]; then
  IFS= read -rs address || [[ -n ${address:-} ]]
  [[ $address == http://* ]] || exit 1
  private_script=$(sed "s/^readonly frontend_endpoint_digest=.*/readonly frontend_endpoint_digest=$frontend_endpoint_digest/" build/production.sh)
  verify_http "$address" "$private_script"
  if output=$(PRODUCTION_API_URL=$address source build/production.sh validate 2>&1); then exit 1; fi
  [[ $output == *端点未审批* && $output != *"$address"* ]]
  authority=${address#http://}
  path=/${authority#*/}
  authority=${authority%%/*}
  alternate_port=1
  if [[ $authority == *:1 ]]; then alternate_port=2; fi
  for variant in "http://${authority%%:*}:$alternate_port$path" "$address/" "${address/http:/https:}" "$address?other" "$address#other"; do
    for action in validate release; do
      if output=$(fixture_script=$private_script PRODUCTION_API_URL=$variant run_case "$action" 2>&1); then exit 1; fi
      assert_rejection "$output"
      [[ $output != *"$address"* ]]
    done
  done
  echo 'PASS 私有 HTTP 原文匹配、四请求离线组装、前端未启用'
  exit 0
fi
sample=http://production.invalid:8123/createAndStart
sample_digest=$(printf %s "$sample" | sha256sum)
http_script=$(sed "s/^readonly http_deployment_endpoint_digest=.*/readonly http_deployment_endpoint_digest=${sample_digest%% *}/" <<<"$fixture_script")
verify_http "$sample" "$http_script"
for variant in "$sample/" "$sample?query" "$sample#fragment" "${sample/8123/8124}" "${sample/http:/https:}" "${sample/production/demo}" "${sample/Start/start}"; do
  for action in validate release; do
    if output=$(fixture_script=$http_script PRODUCTION_API_URL=$variant run_case "$action" 2>&1); then exit 1; fi
    assert_rejection "$output"
  done
done
echo 'PASS 独立 HTTP 摘要、端口、路径、协议、原文和请求配置'
for action in validate release; do
  for field in PRODUCTION_API_URL PRODUCTION_NETWORK_NAME; do
    if output=$(export "$field=private-marker"; run_case "$action" 2>&1); then exit 1; fi
    assert_rejection "$output"
    case $field in
      PRODUCTION_API_URL) [[ $output == *"PRODUCTION_API_URL 格式错误"* ]] ;;
      PRODUCTION_NETWORK_NAME) [[ $output == *"PRODUCTION_NETWORK_NAME 必须以 production- 开头"* ]] ;;
    esac
  done
done
echo 'PASS 地址格式与网络名前缀单独诊断，不输出参数值'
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
    release) [[ $(grep -c mock-push <<<"$output") == 4 && $(printf '%s\n' "$output" | grep -c mock-request) == 4 ]] ;;
  esac
done
overrides=(
  CNB_IS_RETRY= CNB_IS_RETRY=1 CNB_IS_RETRY=unknown CNB_IS_RETRY=' ' CNB_IS_RETRY=False
  PRODUCTION_API_URL=https://demo.invalid/path PRODUCTION_API_URL=https://production.invalid/other
  PRODUCTION_API_URL=https://production.invalid:443/createAndStart
  PRODUCTION_API_URL=https://production.invalid/createAndStart/
  PRODUCTION_WEB_VUE_ENVIRONMENTS='{"VITE_API_URL":"http://production.invalid"}'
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
if output=$(MOCK_DIGEST=bad run_case release 2>&1); then exit 1; fi
[[ $output == *镜像摘要无法确认* && $output != *mock-request* ]]
for point in web-api web-vue; do
  output=$(ADVANCE_AFTER=$point run_case release 2>&1)
  [[ $output == *"$point 后 main 已推进至"* && $(printf '%s\n' "$output" | grep -c mock-request) == 4 ]]
  [[ $(grep -c '已受理 HTTP 200 健康未核验' <<<"$output") == 4 && $(grep -c ' sha256:' <<<"$output") == 4 ]]
  [[ $output != *部署成功* && $output != *private-marker* ]]
done
for failure in 500 timeout 301 302 303 307 308; do
  if output=$(fixture_script=$http_script PRODUCTION_API_URL=$sample SECOND_RESULT=$failure ADVANCE_AFTER=client-api run_case release 2>&1); then exit 1; fi
  [[ $output == *批次失败* && $output == *"client-api 后 main 已推进至"* && $(printf '%s\n' "$output" | grep -c mock-request) == 2 ]]
  [[ $output == *"web-api 已受理 HTTP 200 健康未核验"* && $output == *"client-api 未知"* ]]
  [[ $output == *"hub-api 未发 健康未核验"* && $output == *"web-vue 未发 健康未核验"* ]]
  [[ $output != *private-marker* && $output != *.invalid* && $output != *部署成功* ]]
  if [[ $failure == timeout ]]; then [[ $output == *请求超时* ]]; else [[ $output == *"未知 HTTP $failure"* ]]; fi
done
echo 'PASS 首次前拒绝推进、批中及末次后观察、摘要、第二请求 500 和超时四服务核查清单'
# 复现 Python 启动 Bash 时的区域设置。直接检查子进程退出码及原始输出。
python3 -B - <<'PYTHON'
from pathlib import Path
import os
import subprocess

setup = Path("build/test-production.sh").read_text(encoding="utf-8").split("# 仅从标准输入读取", 1)[0]
# 仅在内存中向父 shell 插入一次推进，位置在最后一次 check_head 之后、首请求之前。
boundary = "    check_head\n    deploy_batch ;;"
assert Path("build/production.sh").read_text(encoding="utf-8").count(boundary) == 1
advance = """fixture_script=$(printf '%s' "$fixture_script" | sed 's/^    deploy_batch ;;/    REMOTE_HEAD=bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb; deploy_batch ;;/')
"""
for failure, expected, requests in [("", 0, 4), ("500", 1, 2), ("timeout", 1, 2), ("308", 1, 2)]:
    result = subprocess.run(["bash", "-c", setup + advance + "run_case release 2>&1"],
                            env={"PATH": os.environ["PATH"], "SECOND_RESULT": failure, "LC_CTYPE": "UTF-8"},
                            capture_output=True)
    output = (result.stdout + result.stderr).decode("utf-8", errors="strict")
    assert result.returncode == expected and output.count("mock-request ") == requests
    assert output.count("main 已推进至 " + "b" * 40) == requests
    assert output.count("健康未核验") == 4 and "批次 " + "a" * 40 + "，受理不代表健康" in output
    assert "private-marker" not in output and ".invalid" not in output
    assert all(line.endswith(":" + "a" * 40) for line in output.splitlines() if line.startswith("mock-request "))
    if failure:
        assert "client-api 未知" in output and output.count("未发 健康未核验") == 2
    else:
        assert output.count("已受理 HTTP 200 健康未核验") == 4
print("PASS 首请求前单次推进、真实退出码、严格 UTF-8 与四服务中文汇总")
PYTHON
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
release = stages.last
raise unless release.fetch('lock') == {'key' => 'admin-production-release', 'expires' => 3600, 'wait' => false}
raise unless release.fetch('timeout') == '1800s'
# 离线按 CNB 锁语义模拟不同提交竞争同一发布任务，不能证明平台实际调度。
locks = {release.fetch('lock').fetch('key') => Mutex.new}
lock = locks.fetch('admin-production-release')
lock.synchronize do
  contender = Thread.new { locks.fetch(release.fetch('lock').fetch('key')).try_lock }
  raise if contender.value
end
raise unless lock.try_lock
lock.unlock
puts 'PASS 发布任务锁配置及离线竞争模拟，锁释放后可重新获取'
source = 'https://cnb.cool/GameFrameX/GameFrameX.Admin.Production.Secrets/-/blob/main/production.yml'
raise unless stages.map { |stage| stage['imports'] } == [nil, source, nil, source]
raise unless stages.drop(1).map { |stage| stage['script'] } == %w[validate build release].map { |action| "bash build/production.sh #{action}" }
puts 'PASS 代码 → main → 部署正式环境 → web_trigger_admin_production，仅 Owner，无参数'
RUBY
echo 'PASS：四服务离线测试、授权、端点、重跑、入口日志及演示默认值'
