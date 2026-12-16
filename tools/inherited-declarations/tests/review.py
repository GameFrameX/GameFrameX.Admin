"""独立核对发布文件、源码定位和所有候选两端。仅用于验收。"""
import argparse
import csv
import json
from pathlib import Path


def table(path):
    with path.open() as stream:
        return list(csv.DictReader(stream, delimiter="\t"))


def require(condition, message):
    if not condition:
        raise ValueError(message)


def verify(input_root, report):
    actions = json.loads((report / "actions.json").read_text())
    keys = [row["Key"] for row in actions]
    compare = table(report / "reconciliation.tsv")
    expected = [row["key"] for row in compare]
    require(keys == sorted(set(keys)) and keys == expected, "完整键、排序或动作唯一性不一致")
    require(all(r["MVC member"] == r["reflection member"] and r["MVC service"] == r["reflection service"]
                and r["status"] == "一致" for r in compare), "两侧成员不一致")
    require(set(keys) == {row["key"] for row in table(report / "details.tsv")}, "明细漏项")
    unknown = {row["key"] for row in table(report / "unknown.tsv")}
    require(not table(report / "duplicates.tsv"), "发现重复键")
    excluded = [row["key"] for row in table(report / "excluded.tsv") if row["key"]]
    require(not set(keys).intersection(excluded) and len(excluded) == len(set(excluded)), "排除表完整键交叠")
    categories = {"重复候选", "保留或无重复", "不确定"}
    require(all(row["Finding"]["Category"] in categories for row in actions), "分类缺失")
    require(unknown == {r["Key"] for r in actions if r["Finding"]["Category"] == "不确定"}, "未知清单不一致")
    samples = set()
    print("category\tkey\tcheck\trestated or member\tupstream or declaration\tresult")

    def source(location):
        path, line = location.rsplit(":", 1)
        return (input_root / path).read_text(encoding="utf-8-sig").splitlines()[int(line) - 1].strip()

    for row in actions:
        finding = row["Finding"]
        declarations = finding["Declarations"]
        category = finding["Category"]
        require(bool(finding["Pairs"]) == (category == "重复候选"), row["Key"] + " 候选关联不一致")
        for declaration in declarations:
            if declaration["Source"]:
                spelling = declaration["Attribute"].split(".")[-1].removesuffix("Attribute")
                require(spelling in source(declaration["Source"]), declaration["Source"] + " 特性拼写不符")
        for pair in finding["Pairs"]:
            restated, upstream = [[d for d in declarations if d["Source"] == pair[side]
                                   and d["Attribute"] == pair["Attribute"] and d["Level"] == pair["Level"]]
                                  for side in ("Restated", "Upstream")]
            require(len(restated) == len(upstream) == 1, row["Key"] + " 来源不唯一")
            newer, older = restated[0], upstream[0]
            require(newer["Depth"] < older["Depth"] and older["Inherited"] and
                    newer["Arguments"] == older["Arguments"] == pair["Arguments"] and
                    newer["Source"] != older["Source"], row["Key"] + " 可继承性或参数不符")
            if newer["Level"] == "method":
                chain = {link["Member"]: link["Source"] for link in row["Chain"]}
                require(newer["Owner"] in chain and older["Owner"] in chain and
                        "override" in source(chain[newer["Owner"]]) and
                        any(word in source(chain[older["Owner"]]) for word in ("virtual", "override", "abstract")),
                        row["Key"] + " 无对应源码覆写链")
            print(category, row["Key"], "同链独立声明、可继承、类型参数一致；两端源码已核", newer["Source"], older["Source"], "PASS", sep="\t")
        kind = (category, finding["Reason"], row["Family"], tuple(sorted(d["Attribute"] for d in declarations)))
        if category != "重复候选" and kind not in samples:
            samples.add(kind)
            position = row["Chain"][0]["Source"]
            require(category == "不确定" or bool(source(position)), row["Key"] + " 缺少执行成员")
            print(category, row["Key"], finding["Reason"], position,
                  " | ".join(d["Source"] or "定位不足" for d in declarations), "PASS", sep="\t")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", type=Path, required=True)
    parser.add_argument("--report", type=Path, required=True)
    args = parser.parse_args()
    verify(args.input, args.report)
