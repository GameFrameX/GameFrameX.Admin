"""在验收调用者提供的隔离临时根生成一次性报告副本。"""
import hashlib
import json
import shutil


def change(copy, case):
    version = copy / "version.json"
    identity = json.loads(version.read_text())
    if case in ("swap-source", "drop-row", "wrong-members"):
        path = copy / ("reconciliation.tsv" if case == "wrong-members" else "details.tsv")
        header, *body = [s.split("\t") for s in path.read_text().splitlines()]
        if case == "wrong-members":
            for column in ("MVC member", "reflection member"):
                body[0][header.index(column)] = "other member"
        else:
            rows = [next(r for r in body if r[0] == "Admin.Web GET api/" + service + "/detail" and
                         r[header.index("role")] == "executing-method") for service in ("gamemail", "gameorder")]
            if case == "drop-row":
                body.remove(rows[0])
            else:
                col = header.index("source")
                rows[0][col], rows[1][col] = rows[1][col], rows[0][col]
        path.write_text("".join("\t".join(r) + "\n" for r in [header, *body]))
        identity["reports"][path.name] = hashlib.sha256(path.read_bytes()).hexdigest()
    else:
        for field in case.split("+"):
            section, name = field.split(".")
            value = identity[section][name]
            if name == "checkoutCommit":
                value = "c14eb320d0c102350c57710993a7ae1724e053a8"
            elif isinstance(value, bool):
                value = not value
            elif isinstance(value, int):
                value += 1
            else:
                value = "0" * len(value)
            identity[section][name] = value
    version.write_text(json.dumps(identity, indent=2, ensure_ascii=False) + "\n")


def run(report, root, actions, facts, rebuilt, verify_version, verify_tables):
    cases = ["swap-source", "drop-row", "wrong-members", "input.commit", "input.sha256", "input.files",
             "input.matchesCommit", "tool.checkoutCommit", "tool.sha256", "tool.files", "tool.matchesCommit",
             "input.files+tool.sha256"]
    for case in cases:
        copy = root / case
        shutil.copytree(report, copy)
        change(copy, case)
        try:
            verify_version(copy, rebuilt)
            verify_tables(copy, actions, facts)
        except ValueError as error:
            print(f"报告副本 {case}\t拒绝\t{error}")
        else:
            raise AssertionError(f"{case} 应被拒绝")
