# Admin Web 继承动作声明检查

从已提交的后端源码构建 Web 程序集，在内存中取 MVC 动作描述符，比较 PlatformScoped、MixedScoped、AuthenticatedOnly 和 ApplicationReadAction 的显式声明。报告供人工复核源码。工具不运行 Web 的 Program、Startup 或任何动作，也不计算访问权。

## 复跑

需要 Python 3.11+、本地 Git 对象库、.NET 10 SDK（含 Roslyn）、对应的 ASP.NET Core 运行时及本机已缓存的输入项目 NuGet 包。仅对受信的同版归档使用此命令，MSBuild 会执行归档项目自身的构建目标。检查时清空 NuGet 源并禁用审计与 CLI 工作负载更新。需要强制断网时在操作系统沙箱中运行。整目录原子发布在 POSIX 文件系统验证。

```sh
python3 tools/inherited-declarations/check.py --input "$INPUT" --output "$OUTPUT"
```

`INPUT` 指向含 `GameFrameX.Web.Api/` 的只读 API 目录。`OUTPUT` 可以尚未创建，或为已存在的空目录。两者互相独立。目标使用私有目录模式 0700。已有空目录须属于当前用户、所有者可读写遍历且无扩展 ACL，否则保留原目录并报错。访问检查支持 macOS 与 Linux。下面的命令从仓库根目录准备固定版本的输入。

```sh
base=4ab99f4231d0684a41fe1a2b57e478d2d74dbe84
scratch=$(mktemp -d)
mkdir "$scratch/input"
git archive "$base" GameFrameX.Admin.Unified.Api | tar -xf - -C "$scratch/input"
chmod -R a-w "$scratch/input"
INPUT="$scratch/input/GameFrameX.Admin.Unified.Api"
OUTPUT="$scratch/report"
python3 tools/inherited-declarations/check.py --input "$INPUT" --output "$OUTPUT"
```

输入根及其后代必须为只读普通归档，根链接和树内链接均被拒绝。入口在任何临时写入前检查输入和临时根的位置。编译与报告生成使用树外临时目录，交付文件在输出卷完整关闭后以目录重命名发布。复制故障会清理本次暂存，可用原空目录重试。目录重命名是提交点。提交后清理或 stdout 通知失败时退出 2，stderr 给出已发布位置。按 version.json 的 reports 复算各文件的 SHA-256；需要重跑时选用另一空目录。发布前失败退出 1。构建诊断在 stderr，成功发布后才向 stdout 输出摘要。枚举或构建失败返回非零。已知动作的声明无法证明时，报告保留该动作及缺口。

每次输出的 `version.json` 记录输入文件清单 SHA-256、逐文件核实的输入提交、工具提交及其实际文件清单 SHA-256，并绑定本次各报告文件的摘要。清单以显式目录遍历核对每一项；遇枚举错误、链接或特殊文件立即停止。输入与默认基线不符时 matchesCommit 为 false、commit 为 null；指定 `--input-commit <提交>` 时不匹配即失败。工具参考提交默认取当前工作区 HEAD，`matchesCommit` 表示实有文件、模式及内容是否逐项匹配 Git 树。独立源码包可用 `--repository <本地仓库> --tool-commit <包的完整提交>` 核对身份。元数据中的本地 Git 比对无需远端。

## 从端点到声明

1. 用 Web 程序集的应用名初始化空的框架构建器，只注册 MVC 与同版 `AddAdminServiceControllers`，获取匹配 `IAdminApiController` 的动作描述符。按选择器的 HTTP 约束和真实模板，用 `ApiEndpointIdentity` 生成 `Admin.Web 动词 规范路径`。所有键先检重。
2. 识别三个通用基类 `BaseService<>`、`GenericCrudService<,,,,>`、`GenericCrudSelectService<,,,,>` 声明的公开 HTTP 方法槽。业务基类可提供抽象声明，最终目标须为公开的可执行成员。两侧分别核对根与中间覆写引入的标准选择器及最终公开键，RouteDeclaration 记录引入匹配路由的成员和源码坐标。接口须有真实目标映射，并具有显式 HTTP 标准模板，或目标的当前 MVC 选择器公开标准路由。自定义别名单独检查。
3. 对账一侧从 Web 程序集及其 MVC 部件属性独立发现服务。它遍历上游和实际接口映射，反向查找具体服务的公开方法，依照同版路由规则另算完整键。两侧的完整键、闭合服务和执行方法逐一比较。闭合泛型槽比较使用声明类型和元数据定义标识。
4. 获取实际方法的 `GetBaseDefinition()`，依次访问具有同一槽根的中间覆写。类声明单独沿 `BaseType` 回溯。接口标记单独记为契约证据。每层只读取该成员自己声明的特性。保留构造重载、带类型的位置参数，以及按名称排序的字段和属性参数。以 Roslyn 读取同次构建的参数和语法引用，按开放类型和文档标识匹配到相对文件与行号。
5. 同一层级内，当前有效声明及其连续等价的上游声明形成候选对。越过中间不同参数、跨类与方法、不同槽、接口同名，均不能构成此关系。禁止继承的声明不能作为上游。唯一声明、单纯继承、无声明和明确参数差异各保留理由。源码定位不足、接口多映射、有声明的接口契约、多次可叠加特性、多个作用域标记同时有效等情况进入不确定清单。每个类和方法的有效声明总数逐类型与 CLR 继承结果核对。

## 如何读报告

| 文件 | 用途 |
|---|---|
| `summary.md` | 端点总数、三个分类、已证实的类、方法、接口物理声明数、未定位关联数及候选两端 |
| `version.json` | 输入、工具和发布文件的版本与摘要 |
| `actions.json` | 每个完整键一条，含闭合服务、签名、方法链及各自的源码位置、类层次、真实接口契约、声明与候选对应关系 |
| `details.tsv` | 每个动作与显式声明的关联一行；零声明动作也保留一行 |
| `reconciliation.tsv` | 两套枚举各自导出的键及成员对照 |
| `excluded.tsv` | 自定义端点具备完整键；未公开成员保留服务与签名，键留空 |
| `duplicates.tsv`、`unknown.tsv` | 成功报告的重复键表为空，检测到碰撞时失败诊断列出碰撞各方；不确定项列出具体缺口 |

`Depth=0` 对于方法指实际派发方法（可能位于基类），对于类指具体服务。`effective` 表示该层声明按 CLR 继承有效，`shadowed` 表示被更近的同类型声明遮蔽，`not-inherited` 表示禁止继承，`contract-only` 表示接口来源。同一上游源码可被多个动作消费。对齐实际动作数用 JSON 的键，统计物理声明用层级、特性和源码位置。若位置为空，请同时查看该动作的理由。

## 自测与边界

```sh
python3 tools/inherited-declarations/check.py --input "$INPUT" --output "$scratch/samples" --samples
python3 tools/inherited-declarations/tests/review.py --input "$INPUT" --report "$OUTPUT" --samples-report "$scratch/samples" --swap-regression
python3 tools/inherited-declarations/tests/cli_cases.py --input "$INPUT" --reference "$OUTPUT" --evidence "$scratch/cli-cases"
python3 tools/inherited-declarations/tests/snapshot.py "$INPUT" > "$scratch/inventory.tsv"
```

固定验收可用 `--input-commit`、`--tool-commit` 指定两个本地 Git 对象。验收脚本重新构建输入，以实际执行成员的 PE token 匹配编译器符号，通过 Roslyn 的 OverriddenMethod、AttributeData 及语法引用确定所属成员、覆写关系、类型化参数和文件行列，再逐动作独立计算分类理由及候选两端。版本两侧的提交、匹配状态、实际清单摘要及文件数均须与重建结果一致。逐动作核查理由数组 Reasons；Reason 保存阅读用文字。验收比较明细 16 列及行重数、对账表的两组服务和成员，以及未知清单的键和理由。它也覆盖普通样例中的保留、候选和混合写与纯读并存的不确定情形。互换负例同时更改派生特性行和候选端。CLI 定向测试使用已提交工具，逐次记录中断、重试和路径拒绝的退出码及两路输出。树清单列出相对路径、字节数和 SHA-256，运行前后分别保存并比较。

工具以同版标准路由常量、MVC 部件发现和路由约定为边界。手写新入口可使用相同路由字面值，归类仍要求证明上游声明或真实接口映射。新增宿主、定制 MVC 部件装载器或改变标准继承契约时应重新核对枚举边界。此范围不包括动作体、守卫、菜单、绑定或策略执行。
