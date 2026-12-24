import json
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
            environment["DEPLOY_REQUEST"] = "true"
        result = subprocess.run(["bash", "-c", 'exec 3>&1 1>&2; curl() { cat >&3; if [[ ${DEPLOY_REQUEST:-} == true ]]; then printf "\\n200 0.125"; else echo 200; fi; }; source "$1"',
                                 "offline", f"build/deploy-{service}.sh"], env=environment, capture_output=True, check=True)
        body = json.loads(result.stdout)
        assert all(body[field.lower()] == value for field, value in mappings.items())
        assert b"private-marker" not in result.stderr
        network = {"Name": "fixture", "IsRecreate": False}
        authentication = {"Username": "reader", "Password": "fixture", "Registry": "registry.invalid"}
        if mode == "explicit":
            network.update(Subnet="10.8.0.0", Gateway="10.8.0.1", IpAddress="10.8.0.2")
            authentication.update(Email="reader@example.invalid")
        assert body["NetworkConfig"] == network and body["Auth"] == authentication
    invalid_values = {f"DEPLOY_{prefix}_{field}": '{"private-marker":42}' for field in mappings}
    for name in ("DEPLOY_API_KEY", "DEPLOY_API_URL", "DEPLOY_NETWORK_NAME", f"DEPLOY_{prefix}_CONTAINER_NAME"):
        invalid_values[name] = "private-marker\r\nsecond"
    for name, value in invalid_values.items():
        invalid = {**environment, name: value}
        result = subprocess.run(["bash", "-c", 'curl() { echo unexpected; }; source "$1"',
                                 "offline", f"build/deploy-{service}.sh"], env=invalid, capture_output=True)
        assert result.returncode == 1 and name.encode() in result.stderr
        assert b"private-marker" not in result.stderr + result.stdout and not result.stdout
print("PASS 四脚本 12 组显式兼容、缺省、正式忽略旧参数，逐键核对请求体")
