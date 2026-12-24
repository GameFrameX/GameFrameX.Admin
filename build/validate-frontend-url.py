"""只校验，不规范化或输出浏览器将收到的 VITE_API_URL。"""
import ipaddress
import json
import re
import sys
from urllib.parse import unquote, urlsplit


def valid_address(value):
    # urlsplit 会丢弃某些空白字符，必须先检查原文。入口脚本直接写入 JS 双引号字符串。
    if not isinstance(value, str) or not re.fullmatch(r"""[A-Za-z0-9._~:/?#\[\]@!$&'()*+,;=%-]+""", value):
        return False
    if re.search(r"%(?![0-9A-Fa-f]{2})", value) or re.search(r"[\x00-\x1f\x7f]", unquote(value)):
        return False
    address = urlsplit(value)
    if address.scheme != "https" or not address.hostname or address.username is not None:
        return False
    if address.netloc.endswith(":") or address.port == 0:
        return False
    if address.netloc.startswith("["):
        if not re.fullmatch(r"\[[0-9a-fA-F:.]+\](?::[0-9]+)?", address.netloc):
            return False
        ipaddress.IPv6Address(address.hostname)
        return True
    host = address.hostname.removesuffix(".")
    # 防止浏览器把非常规数字主机当作缩写、八进制或十六进制 IPv4。
    if re.fullmatch(r"[0-9]+|0x[0-9a-f]*", host.split(".")[-1]):
        ipaddress.IPv4Address(host)
        return True
    return len(host) <= 253 and all(
        re.fullmatch(r"[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?", label)
        for label in host.split(".")
    )


try:
    valid = valid_address(json.load(sys.stdin).get("VITE_API_URL"))
except (ValueError, UnicodeError):
    valid = False
sys.exit(0 if valid else 1)
