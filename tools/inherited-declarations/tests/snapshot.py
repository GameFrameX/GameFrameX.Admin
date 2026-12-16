"""按相对路径生成稳定的只读文件清单；diff 可显示新增、缺失和内容变化。"""
import hashlib
from pathlib import Path
import sys

root = Path(sys.argv[1])
for path in sorted(root.rglob("*")):
    if path.is_symlink():
        raise ValueError(f"不支持符号链接：{path}")
    if path.is_file():
        with path.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        print(path.relative_to(root).as_posix(), path.stat().st_size, digest, sep="\t")
