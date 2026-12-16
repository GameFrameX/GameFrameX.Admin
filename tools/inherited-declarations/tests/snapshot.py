"""按相对路径生成稳定的只读文件清单；diff 可显示新增、缺失和内容变化。"""
import hashlib
from pathlib import Path
import stat
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from identity import entries

root = Path(sys.argv[1])
for path, mode in sorted(entries(root)):
    if stat.S_ISREG(mode):
        with path.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        print(path.relative_to(root).as_posix(), path.stat().st_size, digest, sep="\t")
