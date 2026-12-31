# 联合真实 Edge 夹具

从仓根运行（`--work` 必须是尚不存在的目录；可用任意私有可写路径）：

```bash
python3 GameFrameX.Admin.Unified.Vue/e2e/joint-fixtures.py --work "$HOME/Library/Caches/gfx-joint-$(date +%Y%m%d-%H%M%S)"
```

依赖：Python 3 标准库、Docker 中可拉取的 `postgres:16-alpine`、.NET 10 SDK、rsync、Node、已安装的 Vue `node_modules`、系统 Microsoft Edge。入口直接使用项目 Playwright CLI，避免 pnpm 重装共享依赖。不需要提供现有数据库地址、真实账号或密码。

入口复制当前 API/Vue 源码到私有运行目录，先顺序构建三个宿主，再创建带随机 ownership 标签、随机密码、回环端口的新 PostgreSQL 容器，顺序启动 Web、Client、Hub 和独立 Vite。测试只连接新建的数据库。源码和测试哈希记录到 `candidate.json`；整个运行始终使用该快照。不会修改仓库里的业务、helpers、setup 或现有测试。结束时停止自建进程和容器，保留私有运行目录及已停止的测试容器以便取证。

阶段顺序和授权约束：

|阶段|前置及身份|
|---|---|
|query|新装超管零应用，设置 `E2E_QUERY_ISOLATED=1`，测试自行正式创建 A/B|
|members|引导平台账号零应用，设置 `E2E_APPLICATION_MEMBERS_ISOLATED=1`，测试自行通过页面授予/撤权|
|shell|使用原专项，零授权账号由正式账号页面创建|
|zones|A 两服、B 一服、各两分包；仅 A 区服动作的 operator、零授权账号、仅全局账号管理的平台账号；设置所有 `E2E_ZONES_*`|
|audit|正式创建 A/B、五类平台/应用权限账号及模板；注入 A/B/Global/Unknown 合成日志和所有 `E2E_AUDIT_*`|
|audit-read|独立 Audit Read A/B；账号只有 A 的审计读/导出及日志来源查看权限|
|business|同一账号 A 只有邮件查看/详情/发送，B 只有订单查看/详情；导出和发货由原用例显式逐项授予/撤回|
|operations|独立 operations-edge-A/B，只授 A 的首页、区服读取、邮件分类读取和订单读取/汇总；A 两服两订单金额合计 34|
|normal|正式 API 创建独立正常回归应用；原 `setup-superadmin` → `setup-admin` 真实页面明确授予测试管理员/复核人；准备两服、三组合服区服、开服模板及 alpha/beta 分包，启动项目原 merge 协议桩，再运行所有非 application 专项；最后独立执行 application CRUD|

账号、应用、角色和应用成员全部通过正式业务 API 或原测试的页面创建；不向角色/用户/成员表直接写授权，不因失败追加动作。仅日志、玩家、邮件草稿、订单等合成数据写自有测试库。business 接收端沿用原专项的本地游戏服协议替身语义，不构成真实游戏服部署证据。

business 原专项测试固定调用 `e2e/tests/application-business-acceptance.fixture.py`。入口只在**运行副本**用一个小适配器转入本入口 `control` 子命令，使 snapshot/grant/revoke 使用同一 PG，而不再另起 SQLite/Web/Vue；原仓文件和测试断言不变。控制凭据只在私有配置中，页面账号不增加任何权限。

**C408 端点契约差异。** 订单详情沿用 `gamePlayerOrder:detail` 对应的 `GET api/gamePlayerOrder/detail`。导出成功响应通过 `X-Export-Download-Path` 标识可重复下载的服务端对象。新增的 `GET api/file/exportDownload?id=…` 属于应用文件读取，每次校验有效账号、目标应用成员、文件归属和来源模块的读取与导出权限。订单文件要求 `gamePlayerOrder:page` 和 `gamePlayerOrder:export`，没有独立下载按钮。S6 合入时应在 C408 后续端点清单登记此应用级入口，并在 Architecture 的 AdminEndpointGolden 快照登记 `GameFrameX.Core.Service.File.FileService|api/file/exportDownload|GET`。下载用例的 `download.json` 记录同一对象撤权前的字节数、SHA-256、工作簿标记，以及撤权后的 HTTP 与发货结果。

定向运行仍会新建完整独立栈，例如：

```bash
python3 GameFrameX.Admin.Unified.Vue/e2e/joint-fixtures.py --work "$HOME/Library/Caches/gfx-joint-zones-$(date +%s)" --stages zones
python3 GameFrameX.Admin.Unified.Vue/e2e/joint-fixtures.py --work "$HOME/Library/Caches/gfx-joint-business-$(date +%s)" --stages business
```

正常阶段的前置定向检查可加 `--stages normal --normal-grep '开服向导真实|任务调度页可见|vislog'`。这不是完整验收；正常 setup 仍必须通过，专项过滤结果不得并入完整轮统计。调度保持正式启用，开服桩从原脚本允许的 22200–22299 段选择空闲端口。正常应用额外保留正式创建的游戏物品、奖励分组与合成应用访问日志，供编辑/表单/日志用例使用。

在线运维巡查还需要独立游戏服提供真实 online/admin 查询与命令能力；本入口的 merge/provision/business 协议替身仅覆盖各自原有契约。未提供游戏服时，保留并分类这些环境错误，不将其伪装为成功响应。平台菜单、动作权限或旧选择器不匹配须交原用例 owner 处理，不给测试角色追加权限。

`--stages` 接受逗号分隔的阶段；未指定则执行全量。专项使用 `--project=admin --no-deps`，避免原正常 setup 污染零授权身份；正常回归按原 setup 执行。分阶段不是跳过：全量应逐一包含现有全部专项与正常用例。

每阶段保留 `stages/<stage>/report.json`、`Edge.log`、`results/` 截图和 trace、HTML report，`summary.json` 汇总 `expected/unexpected/flaky/skipped` 并报告重复用例。不得把阶段重跑次数加进一次完整验收总数。构建/部署/夹具准备失败另写 `environment-error.json`，退出码 2；有浏览器失败退出码 1；所有执行阶段通过退出码 0。

离线重建汇总（此模式要求已有运行目录，不启动服务或重跑测试）：

```bash
python3 GameFrameX.Admin.Unified.Vue/e2e/joint-fixtures.py --work "$HOME/Library/Caches/<本次运行目录>" --summarize
```

重复检查使用文件、完整 describe/用例路径及 Playwright project；普通管理员与超管组里的同名叶子是两个独立用例。对尚在运行的目录不要执行此命令；等待最后阶段报告完成。

整个运行目录属于私有证据。`private.json`、storageState、宿主日志、trace、错误 DOM 快照以及下载日志可能包含测试密码/令牌；不要直接提交、上传或归档运行目录。对外交接只摘录脱敏统计、失败位置和候选哈希。
