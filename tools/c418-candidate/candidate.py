"""Build the isolated C418 source tree from a git archive without editing the checkout."""
import argparse
from contextlib import ExitStack
import os
from pathlib import Path
import shutil
import subprocess
import tarfile
import tempfile


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("build", "test"))
    args = parser.parse_args()
    repo = Path(__file__).resolve().parents[2]
    with ExitStack() as stack:
        scratch = Path(stack.enter_context(tempfile.TemporaryDirectory(prefix="c418-build-")))
        archive = os.environ.get("C418_SOURCE_ARCHIVE")
        if not archive:
            archive = scratch / "commit.tar"
            subprocess.run(["git", "-C", repo, "archive", "-o", archive, "HEAD"], check=True)

        output = os.environ.get("C418_OUTPUT_DIRECTORY")
        root = Path(output).resolve() if output else scratch / "candidate"
        root.mkdir(exist_ok=False)
        with tarfile.open(archive) as source:
            source.extractall(root, filter="data")

        overlay = root / "tools/c418-candidate/source/GameFrameX.Admin.Unified.Api"
        api = root / "GameFrameX.Admin.Unified.Api"
        shutil.copytree(overlay, api, dirs_exist_ok=True)
        # Tests which enumerate the repository should see exactly one implementation.
        shutil.rmtree(root / "tools/c418-candidate")
        command = ["dotnet", args.action, "GameFrameX.Admin.Unified.slnx"]
        if args.action == "test":
            command += ["--logger", "trx;LogFileName=c418.trx", "--results-directory", str(root / "results")]
        return subprocess.run(command, cwd=api).returncode


if __name__ == "__main__":
    raise SystemExit(main())
