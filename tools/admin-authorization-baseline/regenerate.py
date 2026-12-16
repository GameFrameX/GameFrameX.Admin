"""从固定原版的 MVC 描述符重建实现身份，并与独立冻结的端点标记逐键核对。"""
import argparse
import csv
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import tarfile
import tempfile

ANCHOR = "eb6f5624222b6f5c04107f6300e371c8e4965b06"
DIGEST = "782ecc23b63f8c49bc9d3758254e5ce9f97d487becef8ce5c4f0ac81c46e00d7"
FIELDS = ("is_public", "is_authenticated_only", "is_platform_scoped", "is_mixed_scoped", "is_read_action")


def verify(original, frozen):
    with frozen.open(encoding="utf-8", newline="") as stream:
        expected = {}
        for record in csv.DictReader(stream, delimiter="\t"):
            key = tuple(record[field] for field in ("host", "http_method", "route_path"))
            if key in expected:
                raise ValueError(f"原始端点快照出现重复键 {key}")
            expected[key] = "".join({"True": "1", "False": "0"}[record[field]] for field in FIELDS)
    with original.open(encoding="utf-8", newline="") as stream:
        for host, verb, path, flags, identity in csv.reader(stream, delimiter="\t"):
            if expected.pop((host, verb, path), None) != flags or not identity:
                raise ValueError(f"独立快照与原版 MVC 不一致 {host} {verb} {path}")
    if expected:
        raise ValueError(f"原版 MVC 缺少 {len(expected)} 个冻结键")
    actual = hashlib.sha256(original.read_bytes()).hexdigest()
    if actual != DIGEST:
        raise ValueError(f"原版实现摘要不一致 {actual}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("endpoints", type=Path, help="原版新装首启的 endpoints.tsv")
    parser.add_argument("output", type=Path, help="接收已核对结果的新目录")
    args = parser.parse_args()
    tool = Path(__file__).resolve().parent
    repo = tool.parents[1]
    with tempfile.TemporaryDirectory() as scratch:
        work = Path(scratch).resolve()
        archive = work / "source.tar"
        subprocess.run(["git", "-C", repo, "archive", "-o", archive, ANCHOR, "GameFrameX.Admin.Unified.Api"], check=True)
        with tarfile.open(archive) as stream:
            stream.extractall(work, filter="data")
        project = work / "tools/admin-authorization-baseline"
        shutil.copytree(tool, project, ignore=shutil.ignore_patterns("bin", "obj"))
        formatter = Path("tools/c418-candidate/source/GameFrameX.Admin.Unified.Api/GameFrameX.Core/Authorization/Contracts/EndpointImplementationIdentity.cs")
        (work / formatter).parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(repo / formatter, work / formatter)
        env = dict(os.environ, OriginalApi=str(work / "GameFrameX.Admin.Unified.Api"))
        output = work / "implementations.tsv"
        guards = work / "guard-references.tsv"
        subprocess.run(["dotnet", "run", "--project", project / "Baseline.csproj", "--", output, guards], env=env, check=True)
        verify(output, args.endpoints)
        args.output.mkdir(parents=True, exist_ok=False)
        for result in (output, guards):
            shutil.copyfile(result, args.output / result.name)
        print(f"{ANCHOR}  {DIGEST}")


if __name__ == "__main__":
    main()
