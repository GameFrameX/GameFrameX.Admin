"""将只读文件清单、Git 对象身份和已交付报告绑定为可复查的版本清单。"""
import hashlib
import json
import os
import stat
from pathlib import Path
import subprocess

BASELINE = "4ab99f4231d0684a41fe1a2b57e478d2d74dbe84"
API = "GameFrameX.Admin.Unified.Api"
TOOL_PATH = "tools/inherited-declarations"


def git(repository, *args):
    return subprocess.check_output(["git", "-C", str(repository), "--no-replace-objects", *args])


def entries(root):
    """以 lstat 和显式 scandir 完整遍历；拒绝链接、特殊条目和读取失败。"""
    info = root.lstat()
    if not stat.S_ISDIR(info.st_mode):
        raise ValueError(f"清单根必须是普通目录：{root}")
    def visit(directory):
        with os.scandir(directory) as scan:
            children = sorted(Path(entry.path) for entry in scan)
        for path in children:
            mode = path.lstat().st_mode
            if stat.S_ISDIR(mode):
                yield path, mode
                yield from visit(path)
            elif stat.S_ISREG(mode):
                yield path, mode
            else:
                raise ValueError(f"清单要求无符号链接，仅接纳普通目录和文件：{path}")
    yield from visit(root)


def files(root):
    digest = hashlib.sha256()
    blobs = {}
    for path, mode in sorted(entries(root)):
        if stat.S_ISREG(mode):
            name = path.relative_to(root).as_posix()
            data = path.read_bytes()
            digest.update(f"{name}\t{len(data)}\t{hashlib.sha256(data).hexdigest()}\n".encode())
            blob = hashlib.sha1(f"blob {len(data)}\0".encode() + data).hexdigest()
            blobs[name] = ("100755" if mode & 0o111 else "100644", blob)
    return digest.hexdigest(), blobs


def tracked(repository, commit, prefix):
    listing = git(repository, "ls-tree", "--full-tree", "-rz", f"{commit}:{prefix}")
    if not listing:
        raise ValueError(f"指定提交缺少可核对的文件清单：{commit}:{prefix}")
    result = {}
    for entry in listing.split(b"\0"):
        if entry:
            header, name = entry.split(b"\t", 1)
            mode, kind, oid = header.decode().split()
            if kind != "blob":
                raise ValueError(f"目录含未支持的 Git 对象：{kind}")
            result[name.decode()] = (mode, oid)
    return result


def versions(source, tool, repository, input_ref=None, tool_ref="HEAD"):
    tool_commit = git(repository, "rev-parse", "--verify", f"{tool_ref}^{{commit}}").decode().strip()
    input_commit = git(repository, "rev-parse", "--verify", f"{input_ref or BASELINE}^{{commit}}").decode().strip()
    input_digest, input_blobs = files(source)
    tool_digest, tool_blobs = files(tool)
    matches = input_blobs == tracked(repository, input_commit, API)
    if input_ref and not matches:
        raise ValueError("输入树与指定输入提交不匹配")
    return {"input": {"commit": input_commit if matches else None, "matchesCommit": matches, "sha256": input_digest, "files": len(input_blobs)},
            "tool": {"checkoutCommit": tool_commit, "matchesCommit": tool_blobs == tracked(repository, tool_commit, TOOL_PATH),
                     "sha256": tool_digest, "files": len(tool_blobs)}}


def bind(stage, identity):
    identity["reports"] = {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(stage.iterdir())}
    (stage / "version.json").write_text(json.dumps(identity, indent=2, ensure_ascii=False) + "\n")
