"""重新编译只读输入，以编译器源码事实独立复核交付报告。"""
import argparse
from collections import defaultdict
from copy import deepcopy
import csv
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile

TOOL = Path(__file__).resolve().parents[1]
FIELDS = ("Level", "Owner", "Depth", "Attribute", "Arguments", "Inherited", "AllowMultiple", "Source")
PREFIX = "GameFrameX.Core.Authorization."


def require(condition, message):
    if not condition:
        raise ValueError(message)


def table(report, name):
    with (report / name).open() as stream:
        return list(csv.DictReader(stream, delimiter="\t"))


def conclusion(fact):
    """以源码链中各层的最近声明推断可核查的理由；缺少事实时不签认。"""
    declarations = fact["Declarations"]
    groups = defaultdict(list)
    gaps, differences, reasons, pairs, effective = set(), set(), set(), set(), set()
    if len(fact["Contracts"]) > 1:
        gaps.add("同一目标对应多个接口契约，需复核契约语义")
    for d in declarations:
        if d["Source"] is None:
            gaps.add("无法唯一定位特性源码：" + d["Attribute"])
        if d["Level"] == "interface":
            d.update(Role="interface-contract", State="contract-only")
            gaps.add("接口有显式声明；CLR 不沿接口映射继承方法特性")
            continue
        groups[d["Level"], d["Attribute"]].append(d)
    for (level, attr), rows in groups.items():
        applicable = []
        for d in sorted(rows, key=lambda x: x["Depth"]):
            first = d["Depth"] == 0
            d["Role"] = (("service-class" if first else "base-class") if level == "class" else
                         ("executing-method" if first else "override-ancestor"))
            if not first and not d["Inherited"]:
                d["State"] = "not-inherited"
                differences.add("上游特性禁止继承")
                continue
            d["State"] = "effective" if not applicable or d["AllowMultiple"] else "shadowed"
            applicable.append(d)
            effective.add(attr)
            if d["AllowMultiple"]:
                gaps.add("允许叠加的特性需要逐项判断重复应用的语义")
            if level == "class":
                reasons.add("具体服务类唯一声明" if first else "从基类取得类级声明")
            elif not first:
                reasons.add("从上游覆写链继承，执行成员未重申")
            else:
                reasons.add("执行方法唯一显式声明" if fact["Direct"] else "直接执行基类方法，服务未重申")
        for newer, older in zip(applicable, applicable[1:]):
            if newer["Depth"] == older["Depth"]:
                gaps.add("同一成员有多处同类型声明")
            if newer["Arguments"] != older["Arguments"]:
                differences.add("同一链最近声明的参数不同")
                break
            pairs.add((level, attr, newer["Arguments"], newer["Source"], older["Source"]))
    scope = {PREFIX + name + "Attribute" for name in ("PlatformScoped", "MixedScoped", "AuthenticatedOnly")}
    if len(effective & scope) > 1:
        gaps.add("多个作用域标记同时有效，无法从声明确定优先级")
    if {PREFIX + n + "Attribute" for n in ("MixedScoped", "ApplicationReadAction")} <= effective:
        gaps.add("混合资源写入口与应用纯读声明同时有效")
    if gaps:
        category, reasons, pairs = "不确定", gaps, set()
    elif pairs:
        category, reasons = "重复候选", {"同层级同一继承链的独立重申，与可继承的最近上游声明类型及参数一致"}
    else:
        category, reasons = "保留或无重复", differences or reasons or {"类层次及实际方法覆写链均无四类显式声明"}
    if any(link["Source"] is None for link in fact["Chain"]):
        category, pairs = "不确定", set()
        reasons = reasons | {"执行或上游成员缺少唯一源码位置"}
    return category, reasons, pairs


def check_action(row, fact):
    key, finding = row["Key"], row["Finding"]
    for field in ("Key", "Service", "Method", "Chain", "ClassChain", "Contracts"):
        require(row[field] == fact[field], f"{key} 与重新编译的 {field} 不符")
    category, reasons, pairs = conclusion(fact)
    def declaration_rows(rows):
        return sorted(json.dumps([d[f] for f in (*FIELDS, "State", "Role")], ensure_ascii=False) for d in rows)
    require(declaration_rows(finding["Declarations"]) == declaration_rows(fact["Declarations"]),
            f"{key} 特性位置、所属成员或参数与源码不符")
    require(finding["Category"] == category and set(finding["Reason"].split("；")) == reasons,
            f"{key} 分类或理由与源码不符")
    columns = ("Level", "Attribute", "Arguments", "Restated", "Upstream")
    actual = [tuple(p[c] for c in columns) for p in finding["Pairs"]]
    require(len(actual) == len(pairs) and set(actual) == pairs, f"{key} 候选两端与源码槽不符")


def verify(report, facts, regression):
    actions = json.loads((report / "actions.json").read_text())
    keys = [row["Key"] for row in actions]
    compare = table(report, "reconciliation.tsv")
    require(keys == sorted(set(keys)) == [f["Key"] for f in facts] == [r["key"] for r in compare], "完整键不一致")
    require(all(r["MVC member"] == r["reflection member"] and r["MVC service"] == r["reflection service"]
                and r["status"] == "一致" for r in compare), "对账成员不一致")
    require(set(keys) == {r["key"] for r in table(report, "details.tsv")}, "明细漏项")
    unknown = {r["key"] for r in table(report, "unknown.tsv")}
    require(unknown == {r["Key"] for r in actions if r["Finding"]["Category"] == "不确定"}, "未知清单不一致")
    excluded = [r["key"] for r in table(report, "excluded.tsv") if r["key"]]
    require(not table(report, "duplicates.tsv") and len(set(keys + excluded)) == len(keys + excluded), "重复键")
    print("key\tcategory\treason\tverified pairs\tresult")
    for row, fact in zip(actions, facts):
        check_action(row, fact)
        finding = row["Finding"]
        print(row["Key"], finding["Category"], finding["Reason"],
              " | ".join(p["Restated"] + " ← " + p["Upstream"] for p in finding["Pairs"]), "PASS", sep="\t")
    if regression:
        by_key = {r["Key"]: r for r in actions}
        by_fact = {r["Key"]: r for r in facts}
        mail, order = [by_key["Admin.Web GET api/" + s + "/detail"] for s in ("gamemail", "gameorder")]
        for row, other in ((mail, order), (order, mail)):
            changed = deepcopy(row)
            pair = changed["Finding"]["Pairs"][0]
            declaration = next(d for d in changed["Finding"]["Declarations"] if d["Source"] == pair["Restated"])
            declaration["Source"] = pair["Restated"] = other["Finding"]["Pairs"][0]["Restated"]
            try:
                check_action(changed, by_fact[row["Key"]])
            except ValueError as error:
                require("所属成员" in str(error), "互换负例没有触发所属成员校验")
                print(f"互换位置按预期拒绝：{error}", file=sys.stderr)
            else:
                raise ValueError("同名特性位置互换应失败")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", type=Path, required=True)
    parser.add_argument("--report", type=Path, required=True)
    parser.add_argument("--swap-regression", action="store_true")
    parser.add_argument("--samples-report", type=Path, help="复核普通声明样例的候选、保留与不确定理由")
    parser.add_argument("--repository", type=Path, default=TOOL)
    parser.add_argument("--tool-commit", default="HEAD")
    args = parser.parse_args()
    # 临时空间由与生产命令相同的只读预检选定，始终独立构建，不从被审核目录加载事实。
    sys.path.insert(0, str(TOOL))
    sys.dont_write_bytecode = True
    from check import check, temporary_root, validate_input
    source = validate_input(args.input)
    with tempfile.TemporaryDirectory(dir=temporary_root(source)) as temp:
        destination = Path(temp) / "oracle"
        check(source, destination, "facts", args.repository, tool_ref=args.tool_commit)
        verify(args.report, json.loads((destination / "facts.json").read_text()), args.swap_regression)
        published = json.loads((args.report / "version.json").read_text())
        rebuilt = json.loads((destination / "version.json").read_text())
        require(published["input"]["sha256"] == rebuilt["input"]["sha256"], "验证器与报告的输入指纹不一致")
        require(published["reports"] == {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in args.report.iterdir()
                                          if p.name != "version.json"}, "发布清单与文件内容不一致")
        if args.samples_report:
            samples = json.loads((args.samples_report / "fixture-actions.json").read_text())
            expected = json.loads((destination / "fixture-facts.json").read_text())
            require([r["Key"] for r in samples] == [r["Key"] for r in expected], "样例键不符")
            for row, fact in zip(samples, expected):
                check_action(row, fact)
                print("样例", row["Key"], row["Finding"]["Category"], row["Finding"]["Reason"], "PASS", sep="\t")
                if row["Finding"]["Category"] in ("不确定", "保留或无重复"):
                    changed = deepcopy(row)
                    changed["Finding"]["Reason"] = "假定的理由"
                    try:
                        check_action(changed, fact)
                    except ValueError as error:
                        require("理由" in str(error), "未检测到错误的分类理由")
                    else:
                        raise ValueError("与源码无关的理由应被拒绝")
