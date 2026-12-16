"""对正常 Python 入口做故障注入；保留子命令的真实 stdout、stderr 和退出码。"""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from unittest.mock import patch

sys.dont_write_bytecode = True
TOOL = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOL))
import check
from identity import files, versions


def require(condition, message):
    if not condition:
        raise AssertionError(message)


def child():
    # 只在本测试子进程内替换文件复制。编译、分类、暂存、发布和退出都经过实际入口。
    fault = os.environ.get("TEST_COPY_FAILURE")
    root = os.environ.get("TEST_OBSERVE_ROOT")
    writes = []
    if root:
        observed = Path(root).resolve()

        def audit(event, args):
            if event == "open":
                path, _, flags = args
                if not flags & (os.O_WRONLY | os.O_RDWR | os.O_CREAT | os.O_TRUNC):
                    return
            elif event in ("os.remove", "os.mkdir", "os.rmdir", "os.rename", "os.chmod"):
                path = args[0]
            else:
                return
            if isinstance(path, str) and Path(path).resolve().is_relative_to(observed):
                writes.append([event, path])
        sys.addaudithook(audit)

    copy = check.shutil.copyfileobj

    def interrupt(src, dst):
        if Path(dst.name).name == fault:
            dst.write(src.read(9))
            raise OSError(f"模拟写入中断 {fault}")
        return copy(src, dst)

    with patch.object(check.shutil, "copyfileobj", interrupt):
        code = check.main()
    if root:
        print("input-write-events=" + json.dumps(writes), file=sys.stderr)
        require(not writes, "输入发生瞬时写入")
    return code


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", type=Path, required=True)
    parser.add_argument("--reference", type=Path, required=True)
    parser.add_argument("--evidence", type=Path, required=True)
    args = parser.parse_args()
    source = check.validate_input(args.input)
    destination = args.evidence.resolve()
    destination.mkdir(parents=True, exist_ok=False)
    cases = []

    def run(label, src, out, code, message=None, **env):
        cmd = [sys.executable, "-B", __file__, "child", "--input", str(src), "--output", str(out)]
        with (destination / (label + ".stdout")).open("wb") as stdout, (destination / (label + ".stderr")).open("wb") as stderr:
            result = subprocess.run(cmd, stdout=stdout, stderr=stderr, env={**os.environ, **env})
        observed = (destination / (label + ".stdout")).read_text()
        diagnostics = (destination / (label + ".stderr")).read_text()
        require(result.returncode == code, f"{label} 退出 {result.returncode}，期望 {code}")
        if code:
            require(not observed and message in diagnostics, label + " 失败信号不完整")
        else:
            require(observed == (out / "summary.md").read_text(), label + " stdout 摘要不完整")
        if "TEST_OBSERVE_ROOT" in env:
            require("input-write-events=[]" in diagnostics, label + " 缺少零写入证据")
        cases.append({"case": label, "command": cmd, "environmentOverrides": env, "exit": result.returncode,
                      "stdoutBytes": len(observed.encode()), "stderrBytes": len(diagnostics.encode()),
                      "outputFiles": sorted(p.name for p in out.iterdir()) if out.is_dir() else []})

    def same_report(out):
        ref = args.reference
        require(files(out) == files(ref), "重试报告与完整参考报告不一致")

    with tempfile.TemporaryDirectory(dir=check.temporary_root(source)) as name:
        work = Path(name)
        for filename in ("details.tsv", "summary.md"):
            key = filename.split(".")[0]
            out = work / key
            out.mkdir()
            run(key + "-failure", source, out, 1, "模拟写入中断", TEST_COPY_FAILURE=filename)
            require(not list(out.iterdir()), "失败后存在半份报告")
            run(key + "-retry", source, out, 0)
            same_report(out)
        sentry = work / "existing"
        sentry.mkdir()
        (sentry / "summary.md").write_text("保留原件")
        run("existing", source, sentry, 1, "输出必须是空目录")
        require((sentry / "summary.md").read_text() == "保留原件", "已有文件被覆盖")
        # 模拟写入期间另一个发布者完成交付，此时 rename 必须保留其文件。
        stage = work / "stage"
        stage.mkdir()
        (stage / "summary.md").write_text("新结果")
        try:
            check.publish(stage, sentry)
        except OSError:
            require((sentry / "summary.md").read_text() == "保留原件", "并发目标被覆盖")
        else:
            raise AssertionError("非空目录被替换")
        root_link = work / "root-link"
        root_link.symlink_to(source, target_is_directory=True)
        run("root-link", root_link, work / "bad-root", 1, "输入根不能是符号链接", TEST_OBSERVE_ROOT=str(source))
        run("resolved-overlap", source, root_link / "out", 1, "输入与输出目录必须分离", TEST_OBSERVE_ROOT=str(source))
        run("temp-inside", source, work / "bad-temp", 1, "临时目录必须位于输入树外",
            TMPDIR=str(source), TEST_OBSERVE_ROOT=str(source))
        fixture = work / "synthetic"
        project = fixture / "GameFrameX.Web.Api/GameFrameX.Web.Api.csproj"
        project.parent.mkdir(parents=True)
        project.write_text("<Project Sdk=\"Microsoft.NET.Sdk\"/>")
        run("writable-and-temp-inside", fixture, work / "bad-writable", 1, "去掉写权限",
            TMPDIR=str(fixture), TEST_OBSERVE_ROOT=str(fixture))
        link = fixture / "linked.cs"
        link.symlink_to(project)
        for p in (project, project.parent, fixture):
            p.chmod(p.stat().st_mode & ~0o222)
        try:
            run("inner-link", fixture, work / "bad-link", 1, "无符号链接", TEST_OBSERVE_ROOT=str(fixture))
        finally:
            fixture.chmod(0o700)
            project.parent.chmod(0o700)
        link.unlink()

        identity = versions(source, TOOL, TOOL)
        changed_input = versions(fixture, TOOL, TOOL)
        other = work / "other-tool"
        check.shutil.copytree(TOOL, other)
        readme = other / "README.md"
        readme.write_text(readme.read_text() + "\n版本指纹样例\n")
        changed_tool = versions(source, other, TOOL)
        require(identity["input"]["commit"] and identity["tool"]["matchesCommit"], "正式组合未绑定提交")
        require(changed_input["input"]["sha256"] != identity["input"]["sha256"] and changed_input["input"]["commit"] is None,
                "不同输入未区分")
        require(changed_tool["tool"]["sha256"] != identity["tool"]["sha256"] and not changed_tool["tool"]["matchesCommit"],
                "不同工具源码未区分")
        (destination / "identities.json").write_text(json.dumps({"reference": identity, "changedInput": changed_input,
            "changedTool": changed_tool}, indent=2) + "\n")
    (destination / "results.json").write_text(json.dumps(cases, indent=2, ensure_ascii=False) + "\n")
    print(f"{len(cases)} 条子进程退出、双故障重试、非空目标并发保护及三组版本身份验证通过")


if __name__ == "__main__":
    if len(sys.argv) > 1 and sys.argv[1] == "child":
        del sys.argv[1]
        sys.exit(child())
    main()
