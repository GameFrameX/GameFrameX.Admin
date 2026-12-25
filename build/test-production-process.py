import json
from pathlib import Path
import os
import re
import shlex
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

# 用只读演示配置替代容器文件，单独截取配置内容和日志，不启动 nginx。
script = Path("build/entrypoint.sh").read_text()
script = script.replace('  sed -n ', """  printf '%s' '{"VITE_API_URL":"https://default.invalid"}' | sed -n """)
script = script.replace(' "$CONFIG_FILE" | head', ' | head')
script = script.replace('cat > "$CONFIG_FILE"', 'cat >&3').replace("exec nginx -g 'daemon off;'", "")
for address in ("", "https://override.invalid"):
    result = subprocess.run(["sh", "-c", "exec 3>&1 1>&2\n" + script],
                            env={"VITE_API_URL": address}, capture_output=True, text=True, check=True)
    assert '"VITE_API_URL": "' + (address or "https://default.invalid") + '"' in result.stdout
    assert ".invalid" not in result.stderr and "VITE_API_URL" not in result.stderr

# 直接调用四个脚本，覆盖显式旧调用、缺省、正式调用忽略旧 DEPLOY 值。

for service, prefix in (("web-api", "WEB"), ("client-api", "CLIENT"), ("hub-api", "HUB"), ("web-vue", "WEB_VUE")):
    for mode in ("explicit", "automatic", "production"):
        environment = dict(PATH=os.environ["PATH"], IMAGE_TAG="registry.invalid/service:fixture",
                           DEPLOY_API_URL="https://deployment.invalid/test", DEPLOY_API_KEY="fixture",
                           DEPLOY_NETWORK_NAME="fixture", DEPLOY_AUTH_REGISTRY="registry.invalid",
                           DEPLOY_AUTH_USERNAME="reader", DEPLOY_AUTH_PASSWORD="fixture")
        environment[f"DEPLOY_{prefix}_CONTAINER_NAME"] = service
        mappings = {"PORTS": {"18080": "8080"}, "VOLUMES": {"/fixture path": "/data"},
                    "ENVIRONMENTS": {"QUOTED": '  private-marker "test" \\line\nnext  '}}
        for field, mapping in mappings.items():
            environment[f"DEPLOY_{prefix}_{field}"] = json.dumps(mapping, indent=2)
        if mode != "automatic":
            environment.update(DEPLOY_NETWORK_GATEWAY="10.8.0.1", DEPLOY_AUTH_EMAIL="reader@example.invalid")
            environment[f"DEPLOY_{prefix}_IP_ADDRESS"] = "10.8.0.2"
        if mode == "production":
            environment.update(DEPLOY_REQUEST="true", DEPLOY_NETWORK_SUBNET="198.51.100.0", DEPLOY_NETWORK_GATEWAY="198.51.100.254")
        result = subprocess.run(["bash", "-c", 'exec 3>&1 1>&2; curl() { cat >&3; if [[ ${DEPLOY_REQUEST:-} == true ]]; then printf "\\n200 0.125"; else echo 200; fi; }; source "$1"',
                                 "offline", f"build/deploy-{service}.sh"], env=environment, capture_output=True, check=True)
        body = json.loads(result.stdout)
        assert all(body[field.lower()] == value for field, value in mappings.items())
        assert b"private-marker" not in result.stderr
        network = {"Name": "fixture", "IsRecreate": False}
        authentication = {"Username": "reader", "Password": "fixture", "Registry": "registry.invalid"}
        if mode == "production":
            network.update(Subnet="198.51.100.0", Gateway="198.51.100.254")
        if mode == "explicit":
            network.update(Subnet="10.8.0.0", Gateway="10.8.0.1", IpAddress="10.8.0.2")
            authentication.update(Email="reader@example.invalid")
        assert body["NetworkConfig"] == network and body["Auth"] == authentication
    invalid_values = {f"DEPLOY_{prefix}_{field}": '{"private-marker":42}' for field in mappings}
    for name in ("DEPLOY_NETWORK_SUBNET", "DEPLOY_NETWORK_GATEWAY", "DEPLOY_API_KEY", "DEPLOY_API_URL", "DEPLOY_NETWORK_NAME", f"DEPLOY_{prefix}_CONTAINER_NAME"):
        invalid_values[name] = "private-marker\r\nsecond"
    for name, value in invalid_values.items():
        invalid = {**environment, name: value}
        result = subprocess.run(["bash", "-c", 'curl() { echo unexpected; }; source "$1"',
                                 "offline", f"build/deploy-{service}.sh"], env=invalid, capture_output=True)
        assert result.returncode == 1 and name.encode() in result.stderr
        assert b"private-marker" not in result.stderr + result.stdout and not result.stdout
print("PASS 四脚本 12 组显式兼容、缺省、正式显式网络与动态地址，逐键核对请求体")

# 同一离线入口先 build，再按构建结果决定是否 release。通过父进程标记核验 wait。
simulation = r'''
docker() {
  if [[ $1 == push ]]; then
    echo "push $2" >&3
    echo "$CNB_COMMIT: digest: sha256:$CNB_COMMIT${CNB_COMMIT:0:24} size: 123"
    return 0
  fi
  [[ $1 == build && $2 == -f && $4 == -t && $6 == --progress=plain && $# == 7 ]] || exit 91
  local name=${5##*/}
  name=${name%%:*}
  [[ $5 == "$(image_name "$name")" && -z ${!DEPLOY_@} ]] || exit 92
  if [[ $name == web-vue ]]; then
    [[ $3 == GameFrameX.Admin.Unified.Vue/Dockerfile && $7 == . ]] || exit 93
    echo '#7 [build 1/2] RUN pnpm install private-marker'
    echo '#8 [build 2/2] RUN pnpm run build'
  else
    [[ $7 == GameFrameX.Admin.Unified.Api && $3 == "$7/Dockerfile.$name" ]] || exit 94
    echo '#7 [build 1/2] RUN dotnet restore private-marker'
    echo '#8 [build 2/2] RUN dotnet publish'
  fi
  echo '#7 DONE 0.3s'
  echo "start $name" >&3
  if [[ $name == web-vue && $FAIL_SERVICE != web-vue ]]; then sleep 0.4; else sleep 0.08; fi
  echo "finish $name" >&3
  if [[ $name == "$FAIL_SERVICE" ]]; then echo '#8 ERROR: private-marker' >&2; exit 95; fi
  echo '#8 DONE 1.2s'
}
status=0
run_case build 2>&1 || status=$?
echo "joined $status"
[[ $status == 0 ]] || exit "$status"
run_case release 2>&1
'''
services = ["web-api", "client-api", "hub-api", "web-vue"]
for failure in [""] + services:
    result = subprocess.run(["bash", "-c", setup + simulation],
                            env={"PATH": os.environ["PATH"], "FAIL_SERVICE": failure},
                            capture_output=True, text=True, timeout=30)
    output = result.stdout + result.stderr
    assert "private-marker" not in output and ".invalid" not in output
    assert result.returncode == int(bool(failure))
    assert output.index("start web-vue") < output.index("finish web-api")
    assert output.index("start web-api") < output.index("finish web-vue")
    expected = services[:services.index(failure)+1] if failure in services[:3] else services[:3]
    assert [line for line in output.splitlines() if line.startswith(("start ", "finish ")) and "web-vue" not in line] == [
        f"{event} {service}" for service in expected for event in ("start", "finish")]
    for service in expected + ["web-vue"]:
        assert output.index("finish " + service) < output.index("joined ")
        assert service + " build " in output
    if failure:
        assert "push " not in output and "mock-request" not in output
        assert "exit=95" in output and "#8 ERROR:" in output
    else:
        for phase in ("install #7 0.3s", "vite #8 1.2s", "restore #7 0.3s", "publish #8 1.2s"):
            assert phase in output
        actions = [line.split()[0] + " " + line.rsplit("/", 1)[1].split(":")[0]
                   for line in output.splitlines() if line.startswith(("push ", "mock-request "))]
        assert actions == [action + " " + service for action in ("push", "mock-request") for service in services]
print("PASS 双路重叠、三 API 串行、四种失败等待且禁发、计时脱敏、推送部署顺序")

# 直接执行 Dockerfile 的架构分支，dotnet 替身仅打印参数。
backend = Path("GameFrameX.Admin.Unified.Api")
for host in ("web", "client", "hub"):
    source = (backend / ("Dockerfile." + host + "-api")).read_text()
    commands = re.findall(r'^RUN (case .*?\n +dotnet [^\n]+)', source, re.MULTILINE)
    assert len(commands) == 2
    for architecture, runtime in (("arm64", "linux-arm64"), ("amd64", "linux-x64")):
        arguments = []
        for command in commands:
            result = subprocess.run(["/bin/sh", "-c", 'dotnet() { echo "$@"; }; ' + command],
                                    env={"TARGETARCH": architecture, "PATH": "/nonexistent"},
                                    capture_output=True, check=True, text=True)
            arguments.append(shlex.split(result.stdout))
        restore, publish = arguments
        assert restore[0] == "restore" and publish[0] == "publish"
        assert Path(restore[1]).name == publish[1] == f"GameFrameX.{host.title()}.Api.csproj"
        assert restore[2:] == ["-r", runtime, "-p:Configuration=Release", "-p:SelfContained=false", "-p:UseAppHost=false"]
        assert publish[2:] == restore[2:] + ["--no-restore", "-o", "/app/publish"]
    assert all((backend / path).is_file() for path in re.findall(r'^COPY \["([^"]+)"', source, re.MULTILINE))
for path in ("build/default.conf", "build/entrypoint.sh"):
    assert Path(path).is_file() and "!" + path in Path(".dockerignore").read_text().splitlines()
print("PASS 三宿主 arm64/amd64 还原和发布参数、项目清单及前端共享输入")
