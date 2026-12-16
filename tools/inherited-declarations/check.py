#!/usr/bin/env python3
"""离线检查已归档的只读 Admin API 源树。"""
import argparse
import os
from pathlib import Path
import shutil
import stat
import subprocess
import sys
import tempfile

sys.dont_write_bytecode = True
from identity import bind, entries, versions

TOOL = Path(__file__).resolve().parent


def validate_input(raw):
    if raw.is_symlink():
        raise ValueError(f"输入根不能是符号链接：{raw}")
    source = raw.resolve()
    if not (source / "GameFrameX.Web.Api/GameFrameX.Web.Api.csproj").is_file():
        raise ValueError(f"缺少 Admin Web 工程：{source}")
    if source.is_relative_to(TOOL) or TOOL.is_relative_to(source):
        raise ValueError("请使用独立的归档输入")
    for path, mode in [(source, source.stat().st_mode), *entries(source)]:
        if mode & 0o222:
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


def validate_output(source, raw):
    if raw.is_symlink():
        raise ValueError("输出根不能是符号链接")
    output = raw.resolve()
    if source.is_relative_to(output) or output.is_relative_to(source):
        raise ValueError("输入与输出目录必须分离")
    if output.exists() and (not output.is_dir() or any(output.iterdir())):
        raise ValueError("输出必须是空目录")
    return output


def has_acl(path):
    if sys.platform == "darwin":
        listing = subprocess.check_output(["/bin/ls", "-blde", str(path)], env={**os.environ, "LC_ALL": "C"})
        return len(listing.splitlines()) != 1 or b"+" in listing.split(None, 1)[0]
    if sys.platform.startswith("linux"):
        return any(name.startswith("system.posix_acl_") for name in os.listxattr(path))
    raise ValueError("本平台缺少受支持的目录 ACL 检查")


def access_identity(path):
    try:
        st = path.lstat()
    except FileNotFoundError:
        return None
    if (not stat.S_ISDIR(st.st_mode) or st.st_uid != os.geteuid() or st.st_mode & 0o700 != 0o700 or
            has_acl(path)):
        raise ValueError("无法保留目标目录的所有者、访问模式或 ACL，已保留原件")
    return st.st_dev, st.st_ino, st.st_mode, st.st_gid


def private_directory(path):
    path.mkdir(mode=0o700)
    # 父目录可能传递 ACL。仅对本次创建的私有暂存目录移除继承权限。
    if has_acl(path):
        if sys.platform == "darwin":
            subprocess.run(["/bin/chmod", "-N", str(path)], check=True)
        else:
            for name in os.listxattr(path):
                if name.startswith("system.posix_acl_"):
                    os.removexattr(path, name)
    path.chmod(0o700)
    if has_acl(path):
        raise ValueError("无法建立无 ACL 的私有交付目录")


class PublishedError(Exception):
    """目录提交成功，调用方须查验已落盘的版本清单。"""


def emit_summary(summary):
    if summary is not None:
        print(summary, end="", flush=True)


def check(raw, output, mode="inspect", repository=TOOL, input_ref=None, tool_ref="HEAD"):
    source = validate_input(raw)
    root = temporary_root(source)
    output = validate_output(source, output)
    original = access_identity(output)
    identity = versions(source, TOOL, repository, input_ref, tool_ref)
    output.parent.mkdir(parents=True, exist_ok=True)
    committed = False
    try:
        with tempfile.TemporaryDirectory(prefix=".decl-delivery-", dir=output.parent) as temp:
            delivery = Path(temp) / "report"
            private_directory(delivery)
            with tempfile.TemporaryDirectory(prefix="admin-inspect-", dir=root) as work:
                scratch = Path(work)
                stage = scratch / "report"
                stage.mkdir()
                build_report(source, scratch, stage, mode, root)
                bind(stage, identity)
                summary = (stage / "summary.md").read_text() if mode == "inspect" else None
                for item in sorted(stage.iterdir(), key=lambda p: (p.name == "summary.md", p.name)):
                    with item.open("rb") as src, (delivery / item.name).open("xb") as dst:
                        shutil.copyfileobj(src, dst)
            if access_identity(output) != original:
                raise ValueError("交付期间目标目录身份或访问权限改变，已保留原件")
            delivery.rename(output)
            committed = True
        emit_summary(summary)
    except OSError as error:
        if not committed:
            raise
        if isinstance(error, BrokenPipeError):
            # 避免解释器退出时再次刷新关闭的 stdout 改写退出码。
            with open(os.devnull, "wb") as sink:
                os.dup2(sink.fileno(), sys.stdout.fileno())
        raise PublishedError(f"报告已发布到 {output}。请按 version.json 的 reports 核对文件 SHA-256；"
                             f"如需重跑请另选空目录。清理或通知失败：{error}") from error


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
    except PublishedError as error:
        print(error, file=sys.stderr)
        return 2
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        print(f"检查失败，未形成完整结论：{error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
