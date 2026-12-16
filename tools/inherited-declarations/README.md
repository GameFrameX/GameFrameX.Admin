# Admin Web 继承动作声明检查

从已提交的后端源码构建 Web 程序集，在内存中取 MVC 动作描述符，比较 PlatformScoped、MixedScoped、AuthenticatedOnly 和 ApplicationReadAction 的显式声明。报告供人工复核源码。工具不运行 Web 的 Program、Startup 或任何动作，也不计算访问权。

## 复跑

需要 Python 3.11+、.NET 10 SDK（含 Roslyn）、对应的 ASP.NET Core 运行时及本机已缓存的输入项目 NuGet 包。仅对受信的同版归档使用此命令，MSBuild 会执行归档项目自身的构建目标。检查时清空 NuGet 源并禁用审计与 CLI 工作负载更新，缺包会导致本地构建失败。工具工程独立于产品解决方案。

```sh
python3 tools/inherited-declarations/check.py --input "$INPUT" --output "$OUTPUT"
```

`INPUT` 指向含 `GameFrameX.Web.Api/` 的只读 API 目录。`OUTPUT` 可以尚未创建，或为已存在的空目录。两者互相独立。下面的命令从仓库根目录准备固定版本的输入。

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

编译对象、中间项目文件和编译器入参均进入独立临时目录。成功返回 0；输入缺失、可写或包含符号链接、构建失败、重复键或对账失败会输出诊断并返回非零。已知动作的声明无法证明时保留该动作，列入不确定清单。结果中没有时间戳或机器绝对路径；命令输出含构建诊断，应单独保存。

## 从端点到声明

1. 用 Web 程序集的应用名初始化空的框架构建器，只注册 MVC 与同版 `AddAdminServiceControllers`，获取匹配 `IAdminApiController` 的动作描述符。按选择器的 HTTP 约束和真实模板，用 `ApiEndpointIdentity` 生成 `Admin.Web 动词 规范路径`。所有键先检重。
2. 识别三个通用基类 `BaseService<>`、`GenericCrudService<,,,,>`、`GenericCrudSelectService<,,,,>` 声明的公开 HTTP 方法槽。还纳入有真实类继承关系、根方法使用 `CrudActionRoutes` 标准路由的业务基类动作，如日志分页及派生服务继承的导出。通过 `GetInterfaceMap` 确认接口目标，再检查契约或目标采用的标准路由。仅取 MVC 实际公开者。普通服务自己定义的同名选择器在排除表保留记录。通用 CRUD 与业务基类数量分列。
3. 对账一侧从 Web 程序集及其 MVC 部件属性独立发现服务。它遍历上游和实际接口映射，反向查找具体服务的公开方法，依照同版路由规则另算完整键。两侧的完整键、闭合服务和执行方法逐一比较。闭合泛型槽比较使用声明类型和元数据定义标识。
4. 获取实际方法的 `GetBaseDefinition()`，依次访问具有同一槽根的中间覆写。类声明单独沿 `BaseType` 回溯。接口标记单独记为契约证据。每层只读取该成员自己声明的特性。保留构造重载、带类型的位置参数，以及按名称排序的字段和属性参数。以 Roslyn 读取同次构建的参数和语法引用，按开放类型和文档标识匹配到相对文件与行号。
5. 同一层级内，当前有效声明及其连续等价的上游声明形成候选对。越过中间不同参数、跨类与方法、不同槽、接口同名，均不能构成此关系。禁止继承的声明不能作为上游。唯一声明、单纯继承、无声明和明确参数差异各保留理由。源码定位不足、接口多映射、有声明的接口契约、多次可叠加特性、多个作用域标记同时有效等情况进入不确定清单。每个类和方法的有效声明总数逐类型与 CLR 继承结果核对。

## 如何读报告

| 文件 | 用途 |
|---|---|
| `summary.md` | 端点总数、三个分类、实际来源分布及候选两端 |
| `actions.json` | 每个完整键一条，含闭合服务、签名、方法链及各自的源码位置、类层次、真实接口契约、声明与候选对应关系 |
| `details.tsv` | 每个动作与显式声明的关联一行；零声明动作也保留一行 |
| `reconciliation.tsv` | 两套枚举各自导出的键及成员对照 |
| `excluded.tsv` | 自定义端点具备完整键；未公开成员保留服务与签名，键留空 |
| `duplicates.tsv`、`unknown.tsv` | 成功报告的重复键表为空，检测到碰撞时失败诊断列出碰撞各方；不确定项列出具体缺口 |

`Depth=0` 对于方法指实际派发方法（可能位于基类），对于类指具体服务。`effective` 表示该层声明按 CLR 继承有效，`shadowed` 表示被更近的同类型声明遮蔽，`not-inherited` 表示禁止继承，`contract-only` 表示接口来源。同一上游源码可被多个动作消费。对齐实际动作数用 JSON 的键，统计物理声明用层级、特性和源码位置。若位置为空，请同时查看该动作的理由。

## 自测与边界

```sh
python3 tools/inherited-declarations/check.py --input "$INPUT" --output "$scratch/samples" --samples
python3 tools/inherited-declarations/tests/review.py --input "$INPUT" --report "$OUTPUT"
python3 tools/inherited-declarations/tests/snapshot.py "$INPUT" > "$scratch/inventory.tsv"
```

普通声明样例只在样例模式下执行。验收脚本另从交付文件核对集合、候选两端及其覆写位置，并按保留或不确定原因抽样。源码文字复核脚本针对本基线使用的特性拼写和单行声明；新基线如改用别名、跨行签名等，需相应复核。树清单列出相对路径、字节数和 SHA-256，运行前后分别保存并比较。变更证据中保留两份独立归档各自的清单与运行日志。

工具以同版标准路由常量、MVC 部件发现和路由约定为边界。手写新入口可使用相同路由字面值，归类仍要求证明上游声明或真实接口映射。新增宿主、定制 MVC 部件装载器或改变标准继承契约时应重新核对枚举边界。此范围不包括动作体、守卫、菜单、绑定或策略执行。
