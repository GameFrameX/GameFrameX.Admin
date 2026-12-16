#!/usr/bin/env python3
"""离线检查已归档的只读 Admin API 源树。"""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

sys.dont_write_bytecode = True
from identity import bind, versions

TOOL = Path(__file__).resolve().parent


def validate_input(raw):
    if raw.is_symlink():
        raise ValueError(f"输入根不能是符号链接：{raw}")
    source = raw.resolve()
    if not (source / "GameFrameX.Web.Api/GameFrameX.Web.Api.csproj").is_file():
        raise ValueError(f"缺少 Admin Web 工程：{source}")
    if source.is_relative_to(TOOL) or TOOL.is_relative_to(source):
        raise ValueError("请使用独立的归档输入")
    for path in [source, *source.rglob("*")]:
        if path.is_symlink() or path.stat().st_mode & 0o222:
            raise ValueError(f"输入要求无符号链接并已去掉写权限：{path}")
    return source


def temporary_root(source):
    # gettempdir() 会创建测试文件。先用纯路径操作选定并验证临时根。
    name = next((os.environ[k] for k in ("TMPDIR", "TEMP", "TMP") if os.environ.get(k)), "/tmp")
    root = Path(name).resolve(strict=True)
    if not root.is_dir() or root.is_relative_to(source):
        raise ValueError("临时目录必须位于输入树外")
    return root


def build_report(source, scratch, stage, mode, temp_root):
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="1",
               DOTNET_NOLOGO="1", MSBUILDDISABLENODEREUSE="1", TMPDIR=str(temp_root), TMP=str(temp_root), TEMP=str(temp_root))
    config = scratch / "NuGet.Config"
    config.write_text("<configuration><packageSources><clear/></packageSources></configuration>")
    build = ["dotnet", "build", str(TOOL / "Inspect.csproj"), "--artifacts-path", str(scratch / "artifacts"),
             "--disable-build-servers", "-v:q", "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
             f"-p:RestoreConfigFile={config}", f"-p:InputApi={source}",
             "-p:ProvideCommandLineArgs=true", f"-p:CaptureDir={scratch}",
             f"-p:CustomAfterMicrosoftCommonTargets={TOOL / 'CompilerInputs.targets'}"]
    subprocess.run(build, cwd=scratch, env=env, check=True, stdout=sys.stderr)
    executable = scratch / "artifacts/bin/Inspect/debug/Inspect.dll"
    subprocess.run(["dotnet", str(executable), str(source), str(stage), str(scratch), mode],
                   cwd=scratch, env=env, check=True)


def publish(stage, output):
    # 在输出所在卷完整写入并关闭全部文件。POSIX rename 只能取代空目录，
    # 并发交付或用户放入任何文件后均会失败，原有文件得到保留。
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".decl-delivery-", dir=output.parent) as temp:
        delivery = Path(temp) / "report"
        delivery.mkdir()
        for item in sorted(stage.iterdir(), key=lambda p: (p.name == "summary.md", p.name)):
            with item.open("rb") as src, (delivery / item.name).open("xb") as dst:
                shutil.copyfileobj(src, dst)
        delivery.rename(output)


def check(raw, output, mode="inspect", repository=TOOL, input_ref=None, tool_ref="HEAD"):
    source = validate_input(raw)
    root = temporary_root(source)
    if output.is_symlink():
        raise ValueError("输出根不能是符号链接")
    output = output.resolve()
    if source.is_relative_to(output) or output.is_relative_to(source):
        raise ValueError("输入与输出目录必须分离")
    if output.exists() and (not output.is_dir() or any(output.iterdir())):
        raise ValueError("输出必须是空目录")
    identity = versions(source, TOOL, repository, input_ref, tool_ref)
    with tempfile.TemporaryDirectory(prefix="admin-inspect-", dir=root) as temp:
        scratch = Path(temp)
        stage = scratch / "report"
        stage.mkdir()
        build_report(source, scratch, stage, mode, root)
        bind(stage, identity)
        summary = (stage / "summary.md").read_text() if mode == "inspect" else None
        publish(stage, output)
    if summary is not None:
        print(summary, end="")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--samples", action="store_true", help="仅运行隔离分类样例")
    parser.add_argument("--repository", type=Path, default=TOOL, help="含工具及输入提交的本地仓库")
    parser.add_argument("--input-commit", help="显式指定时要求归档逐文件匹配该提交")
    parser.add_argument("--tool-commit", default="HEAD", help="用作工具文件比对的提交")
    args = parser.parse_args()
    try:
        check(args.input, args.output, "samples" if args.samples else "inspect",
              args.repository, args.input_commit, args.tool_commit)
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        print(f"检查失败，未形成完整结论：{error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
