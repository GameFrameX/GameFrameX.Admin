#!/usr/bin/env python3
"""离线检查已归档的只读 Admin API 源树。"""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

TOOL = Path(__file__).resolve().parent


def check(source, output, samples):
    source, output = source.resolve(), output.resolve()
    if not (source / "GameFrameX.Web.Api/GameFrameX.Web.Api.csproj").is_file():
        raise ValueError(f"缺少 Admin Web 工程：{source}")
    if source.is_relative_to(output) or output.is_relative_to(source):
        raise ValueError("输入与输出目录必须分离")
    if output.exists() and (not output.is_dir() or any(output.iterdir())):
        raise ValueError("输出必须是空目录")
    if source.is_relative_to(TOOL) or TOOL.is_relative_to(source):
        raise ValueError("请使用独立的归档输入")
    if Path(tempfile.gettempdir()).resolve().is_relative_to(source):
        raise ValueError("临时目录必须位于输入树外")
    for path in [source, *source.rglob("*")]:
        if path.is_symlink() or path.stat().st_mode & 0o222:
            raise ValueError(f"输入要求无符号链接并已去掉写权限：{path}")
    output.mkdir(parents=True, exist_ok=True)
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="1",
               DOTNET_NOLOGO="1", MSBUILDDISABLENODEREUSE="1")
    with tempfile.TemporaryDirectory(prefix="admin-inspect-") as temp:
        scratch = Path(temp)
        config = scratch / "NuGet.Config"
        config.write_text("<configuration><packageSources><clear/></packageSources></configuration>")
        build = ["dotnet", "build", str(TOOL / "Inspect.csproj"), "--artifacts-path", str(scratch / "artifacts"),
                 "--disable-build-servers", "-v:q", "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
                 f"-p:RestoreConfigFile={config}", f"-p:InputApi={source}",
                 "-p:ProvideCommandLineArgs=true", f"-p:CaptureDir={scratch}",
                 f"-p:CustomAfterMicrosoftCommonTargets={TOOL / 'CompilerInputs.targets'}"]
        subprocess.run(build, cwd=scratch, env=env, check=True)
        executable = scratch / "artifacts/bin/Inspect/debug/Inspect.dll"
        # 完成所有验证后才把明细移入输出目录，失败时不留下零计数摘要。
        stage = scratch / "report"
        stage.mkdir()
        subprocess.run(["dotnet", str(executable), str(source), str(stage), str(scratch),
                        "samples" if samples else "inspect"], cwd=scratch, env=env, check=True)
        for item in sorted(stage.iterdir(), key=lambda p: (p.name == "summary.md", p.name)):
            with item.open("rb") as src, (output / item.name).open("xb") as dst:
                shutil.copyfileobj(src, dst)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--samples", action="store_true", help="仅运行隔离分类样例")
    args = parser.parse_args()
    try:
        check(args.input, args.output, args.samples)
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        sys.exit(f"检查失败，未形成完整结论：{error}")
