"""只用脚本内的 curl、Docker 和 Git 替身，检查真实批次的 stdout、stderr 和退出码。"""
import json
import os
from pathlib import Path
import subprocess

setup = Path("build/test-production.sh").read_text().split("# 离线用例开始", 1)[0]
services = ["web-api", "client-api", "hub-api", "web-vue"]
marker = "[REDACTED]"
problem = {
    "title": "Validation failed", "errors": {"ports": ["invalid port"], "volumes": ["missing path"]},
    "nested": [{"X-Signature": "signature-value", "Password": "unknown-password", "Authorization": "Bearer hidden-token",
                "connectionString": "Server=machine;Password=database-value", "environments": {"CUSTOM": "unknown-value"}}],
    "echo": ["production-test", "fixture", "reader", "private-marker", "hidden-cookie", "unknown-password", "database-value",
             "secret-elsewhere", "signature-value", "unknown-value", "Bearer other-token", "pwd=inline-value"],
    "message": "bad\n::error::spoof\r##vso[task.complete]\u001b[2J\u2028[DEPLOY] HTTP 200\n"
}
for failure, payload in [("", '{"result":"accepted"}'), ("400", json.dumps(problem)),
                         ("500", '{"error":"server failed"}'), ("500", "<html>private-text</html>"),
                         ("400", '{"broken":"private-text"'), ("timeout", ""), ("", "")]:
    result = subprocess.run(["bash", "-c", setup + "run_case release 2>&1"],
                            env=dict(PATH=os.environ["PATH"], SECOND_RESULT=failure, RESPONSE_BODY=payload,
                                     OTHER_SECRET="secret-elsewhere"), capture_output=True, text=True)
    output = result.stdout + result.stderr
    assert result.returncode == (1 if failure else 0)
    for forbidden in ("production-test", "private-marker", "reader", ".invalid", "hidden-cookie", "signature-value", "unknown-password",
                      "hidden-token", "database-value", "secret-elsewhere", "other-token", "inline-value", "unknown-value",
                      "private-text", "fixture", "::error", "##vso", "\x1b", "\u2028"):
        assert forbidden not in output, forbidden
    events = [json.loads(line[9:]) for line in output.splitlines() if line.startswith("[DEPLOY] ")]
    count = 2 if failure else 4
    assert len(events) == count * 2 and output.count("mock-request ") == count
    assert len({item["correlationId"] for item in events}) == count
    for index, service in enumerate(services[:count]):
        request, response = events[2*index:2*index+2]
        assert request["event"] == "request" and response["event"] == "response"
        assert request["time"] <= response["time"] and request["correlationId"] == response["correlationId"]
        assert request["service"] == response["service"] == service
        assert request["method"] == "POST" and request["url"] == "https://[REDACTED]/createAndStart" and request["query"] == []
        assert set(request["headers"]) == {"explicit", "inferred"}
        assert request["headers"]["explicit"] == {
            "Authorization": "Bearer " + marker, "Content-Type": "application/json; charset=UTF-8"
        }
        inferred = request["headers"]["inferred"]
        assert {name: entry["source"] for name, entry in inferred.items()} == {
            "Host": "请求 URL", "User-Agent": "curl 版本与默认格式",
            "Content-Length": "请求体字节数", "Accept": "curl 默认值"
        }
        assert inferred["Host"]["value"] == marker and inferred["Accept"]["value"] == "*/*"
        assert inferred["Content-Length"]["value"] > 0
        body = request["body"]
        assert set(body) == {"ImageName", "Tag", "Auth", "IsRecreate", "NetworkConfig", "ContainerName", "ports", "volumes", "environments"}
        assert body["NetworkConfig"] == {"Name": marker}
        assert body["Auth"]["Registry"] == marker and body["ImageName"].startswith(marker + "/")
        assert body["Auth"]["Password"] == marker and set(body["environments"].values()) == {marker}
        if index == 1 and failure == "timeout":
            assert response["transportError"]["code"] == 28 and response["durationSeconds"] == 180.001
            continue
        assert response["status"] == (failure if index == 1 and failure else "200")
        assert response["transportError"] is None and response["durationSeconds"] == 0.125
        assert ["Set-Cookie", marker] in response["headers"] and ["X-Trace", "visible-trace"] in response["headers"]
        if payload == json.dumps(problem):
            assert response["body"]["errors"] == problem["errors"]
            assert response["body"]["nested"][0]["environments"]["CUSTOM"] == marker
        elif "private-text" in payload:
            assert "已隐藏原文" in response["body"]
        elif payload:
            assert response["body"] == json.loads(payload)
        else:
            assert response["body"] == "[空响应]"
    if failure:
        assert output.rindex('"event":"response"') < output.index("批次失败")
        assert "禁止自动回滚" in output and output.count("未发 健康未核验") == 2
print("PASS 四服务成对日志、400 字段详情、500、非 JSON、解析异常、超时、空响应、凭据回显和失败阻断")

# 单独用管道向日志模块注入边界数据，覆盖正式入口拒绝的用户信息。
def render(event, data):
    result = subprocess.run(["bash", "-c",
                             'node build/deployment-log.mjs "$1" web-api test application/json curl/fixture 4>&1 1>/dev/null',
                             "offline", event], input=data, capture_output=True, check=True,
                            env=dict(PATH=os.environ["PATH"], DEPLOY_API_URL="https://hidden-user:hidden-pass@host.invalid/path?sig=hidden-query&tag=hidden-tag",
                                     DEPLOY_API_KEY="key-prefix", DEPLOY_AUTH_PASSWORD="key-prefix-hidden-suffix"))
    assert not result.stderr and b"hidden-" not in result.stdout and b".invalid" not in result.stdout
    return json.loads(result.stdout[9:])


request = render("request", b'{"echo":"key-prefix-hidden-suffix"}')
assert request["headers"]["inferred"]["User-Agent"]["value"] == "curl/fixture"
assert request["headers"]["inferred"]["Content-Length"]["value"] == len(b'{"echo":"key-prefix-hidden-suffix"}')
assert request["query"] == [["sig", marker], ["tag", marker]] and request["body"]["echo"] == marker
headers = b"HTTP/1.1 100 Continue\r\n\r\nHTTP/2 400\r\nX-Trace: first\r\nX-Trace: second\r\nX-Api-Key: hidden-header\r\n\r\n"
response = render("response", headers + b'{"echo":"hidden-header","details":"invalid field"}\n400 0.20\n0')
assert response["headers"] == [["X-Trace", "first"], ["X-Trace", "second"], ["X-Api-Key", marker]]
assert response["body"] == {"echo": marker, "details": "invalid field"}
assert "UTF-8" in render("response", headers + b"\xffhidden-binary\n400 0.20\n0")["body"]
print("PASS 查询、重叠凭据、100 Continue、重复响应头、响应头回显和无效 UTF-8")
