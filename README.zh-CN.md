<div align="center">

<img src="https://download.alianblank.com/gameframex/gameframex_logo_320.png" alt="GameFrameX Logo" width="160" />

# GameFrameX Admin

[![License](https://img.shields.io/badge/license-blue.svg)](LICENSE.md)
[![Version](https://img.shields.io/github/v/release/GameFrameX/Admin)](https://github.com/GameFrameX/Admin/releases)
[![Documentation](https://img.shields.io/badge/docs-gameframex.doc.alianblank.com-blue)](https://gameframex.doc.alianblank.com)

[![Discord](https://img.shields.io/badge/-5865F2?logo=discord&logoColor=white)](https://discord.gg/VDWUjWMDw9)
[![GitHub](https://img.shields.io/badge/-181717?logo=github&logoColor=white)](https://github.com/GameFrameX/gameframex)
[![Bilibili](https://img.shields.io/badge/-00A1D6?logo=bilibili&logoColor=white)](https://www.bilibili.com/video/BV1yrpeepEn7)
[![Gitee](https://img.shields.io/badge/-C71D23?logo=gitee&logoColor=white)](https://gitee.com/GameFrameX/gameframex)

独立游戏前后端一体化解决方案 · 独立游戏开发者的圆梦大使

<br />

[文档](https://gameframex.doc.alianblank.com) · [快速开始](#快速开始) · QQ群: 467608841 / 233840761
<br />

[English](README.md) | **简体中文** | [繁體中文](README.zh-TW.md) | [日本語](README.ja.md) | [한국어](README.ko.md)

</div>

---

## 项目简介

> 一句话定位：**面向独立游戏开发者的运营 + 联运后台平台**。后端 `.NET 10 + SqlSugar` 三主机（Admin / Client / Hub），前端 `Vue 3 + PrimeVue`，从管理员登录到玩家支付回调一条链路全栈跑通，开箱即用。

**GameFrameX Admin** 是一套**面向游戏运营**的后台系统：管理端给运营 / GM / 客服改菜单、查订单、推版本、看日志；客户端 API 给游戏端登录 / 支付 / 拉配置；Hub API 给外部系统（CI 打包、容器编排、功能开关同步）。一套仓库三套主机，分库部署互不拖累。

它**不是**通用 OA / CRM / 商城系统。菜单、权限、字典、表单、客户端配置等都是围绕"游戏后台"的真实业务场景设计的。

本项目基于 [Admin.NET](https://gitee.com/zuohuaijun/Admin.NET) 二次开发，所有 Furion 框架残留与原 Admin.NET 业务命名已完成替换与重基线（–）。致谢原作者 [zuohuaijun](https://gitee.com/zuohuaijun) 及其贡献者。

### 仓库结构

单仓库（monorepo）：前后端同一套代码库。2026-10-19 起历史子仓 `GameFrameX.Admin.Unified.Api` / `GameFrameX.Admin.Unified.Vue` 已冻结只读、快照并入本仓，新代码只进本仓。

```
Admin/
├── GameFrameX.Admin.Unified.Api/ # .NET 后端：Admin / Client / Hub 三 host + Application / Entity / Core 分层
├── GameFrameX.Admin.Unified.Vue/ # Vue 前端：PrimeVue + Pinia + vue-i18n（5 语言）
├── build/ # Nginx 配置 + 部署脚本（deploy-*.sh / docker-build-push.sh / entrypoint.sh）
├── doc/ # README 配图
├── .github/workflows/ # CI：三 API 镜像与前端镜像构建、前端测试、外部镜像同步
├── docker-compose.yml # 一键全栈编排（PostgreSQL + 三 API + 前端）
├── docker-compose.admin.yml # Admin 独立栈：自带 PostgreSQL + 三 API 宿主，无前端容器
├── .env.example # compose 环境变量模板（复制为 .env 后按需覆盖）
├── AGENTS.md / CLAUDE.md # AI Agent 协作入口（根指令 + readme_i18n 配置）
├── DESIGN.md # 全后台中文设计规范与 AI 验收入口（登录门面子契约见 GameFrameX.Admin.Unified.Vue/DESIGN.md）
└── LICENSE.md # 开源协议
```

## 快速开始

三个宿主必须设置相同的 `GAMEFRAMEX_SECRET_ENCRYPTION_KEY`。首次安装时可用 `openssl rand -hex 32` 生成并保存到密钥管理服务或本机未跟踪的 `.env`。已有密文的部署必须沿用原密钥，丢失后无法恢复。

### 已有 PostgreSQL 部署升级

1. 备份数据库和密钥，停止所有旧宿主。为维护进程显式设置 `CONNECTIONSTRING` 和上述加密密钥。进入 `GameFrameX.Admin.Unified.Api`，执行 `dotnet run --project GameFrameX.Web.Api --no-launch-profile -- --migrate-credentials` 预检。确认目标库和行数后追加 `--apply` 提交，再次预检应为 0 行。该命令仅用于已具备当前表结构的数据库，不启动 Web 服务。
2. 客户端签名切换为带密钥编号的 v2。登录配置使用 `GameSessionLogin:{PackageId}:Channels:{Channel}:ApplicationId`，并显式设置 `Providers:{Provider}`。续登须同时授权原登录方式和 `session`。旧两段会话需重新登录。
3. Apple 验真只提交 StoreKit 2 交易号。存量缺少可信渠道流水的已付订单必须人工核对，发货任务不会代写流水。
4. 首次启动会在事务中升级广告奖励幂等键。分包缺失、格式错误或新旧键冲突时须核实原始交易和发奖记录后再启动。旧授权代次表不再由启动代码删除。
5. 同步发布管理端和调用方。三端响应以数字 `code` 表示结果，移除 `errorCode`。处罚查询和新增权限统一为 `gamePenalty:page` 和 `gamePenalty:add`，启动时仅迁移与原按钮归属及端点匹配的授权。

> 假设你要给一个**新游戏**接一套运营后台。读完这一节你应该能从 0 到登录、能用 TeamS admin 看见菜单树。

### 准备

- .NET 10 SDK
- Node.js ≥ 20（推荐 20）+ pnpm ≥ 11.5.2（`corepack enable`）
- 可达的 PostgreSQL（本地源码默认连接 `127.0.0.1:5432/gameframex_admin`）；本地开发也可显式选择 SQLite

### 步骤

```bash
# 1. 取代码（单仓库，前后端都在内）
git clone https://github.com/GameFrameX/Admin.git
cd Admin

# 2. 起后端（在仓库根目录！连接串相对工作目录解析）
dotnet run --project GameFrameX.Admin.Unified.Api/GameFrameX.Web.Api # Admin API → http://localhost:20802
dotnet run --project GameFrameX.Admin.Unified.Api/GameFrameX.Client.Api # Client API → http://localhost:20808
dotnet run --project GameFrameX.Admin.Unified.Api/GameFrameX.Hub.Api # Hub API → http://localhost:20806

# 3. 起前端
cd GameFrameX.Admin.Unified.Vue
corepack enable
pnpm install
pnpm run dev # 默认 http://localhost:20800（hash 路由）
```

打开浏览器 → 看到登录页 → 账号 `admin` / 密码 `123456`（首次启动 SqlSugar Code-First 会自动建表 + 灌种子）。

### 一条命令全栈（仓库根统一 compose）

```bash
docker compose up -d --build
```

Compose 内置 PostgreSQL + 三个 host（20802/20806/20808）+ Admin 前端（20800，与 `pnpm run dev` 互斥，起容器前先停 dev server），起完等 healthcheck 变绿即可访问。

环境变量统一入口：复制根目录 [`.env.example`](.env.example) 为 `.env` 后按需覆盖（未填写的变量走 compose 默认值；`.env` 不进 git）。

### Admin 独立栈（docker-compose.admin.yml）

生产或隔离环境可改用 Admin 独立 compose：自带 PostgreSQL + 仅三个 API 宿主，不含前端容器——管理台静态站点用统一 compose 的 `web-vue` 或自有静态托管发布。注意 `WEB_VUE_API_URL` 只配置统一 compose 里的 `web-vue` 容器，不会作用于自托管静态站点；自托管时需在构建/发布的 `config/config.js` 中把 `window.__env__.VITE_API_URL` 设为浏览器可达的 Web API 地址。

启动前必须在根目录 `.env`（或运行环境）设置非空 `POSTGRES_PASSWORD`，否则 Compose 会在启动前报错中止。

```bash
docker compose -f docker-compose.admin.yml up -d --build
```

启动顺序由 healthcheck 固定：`pg` → `admin-web`（初始化主库）→ `admin-client` / `admin-hub`。游戏服也在 Docker 里时，先起本栈、等四个 healthcheck 全绿后再起游戏服 compose；两份 compose 互相不 `depends_on`，也不共享 Admin 的 PostgreSQL 数据卷。隔离覆盖（`ADMIN_WEB_PORT` / `ADMIN_CLIENT_PORT` / `ADMIN_HUB_PORT` / `ADMIN_POSTGRES_DATA_DIRECTORY`）同样写根目录 `.env`。

更细的命令与踩坑见 [`GameFrameX.Admin.Unified.Api/README.zh-CN.md`](GameFrameX.Admin.Unified.Api/README.zh-CN.md)（后端手册）与 [`GameFrameX.Admin.Unified.Vue/README.zh-CN.md`](GameFrameX.Admin.Unified.Vue/README.zh-CN.md)（前端手册）。

## 它适合谁 / 不适合谁

| 适合 | 不太适合 |
|---|---|
| 独立 / 小团队游戏，需要一套能跑起来的运营后台 | 你已经有完整后台只想要其中一个模块 |
| 多端（管理 / 客户端 / 外部系统）需要清晰边界 | 单端简单后台（直接用 Admin.NET / vue-next-admin 更轻） |
| 单游戏自运营（区服 / 玩家 / 商业化 / 客户端交付一体化） | 多游戏项目集中运营、SaaS 多租户化需求 |
| 强需求 .NET + SqlSugar 技术栈 | 团队只熟悉 Java / Go / Node |
| 需要多语言（5 语 i18n）+ AI Agent 友好仓库 | — |
| 想要可演进到微服务的单体起步 | — |

## 技术栈

- **后端**：.NET 10 + ASP.NET Core 原生宿主 + SqlSugar（Code-First，34 种 DbType）+ JWT/HMAC + SignalR + Serilog。
- **前端**：Vue 3.5 + Vite 6 + TypeScript strict + PrimeVue 4.5 + Pinia 3 + vue-i18n（5 语言）+ Axios。

完整选型清单与版本矩阵见 [后端 README · 技术栈](GameFrameX.Admin.Unified.Api/README.zh-CN.md#技术栈) 与 [前端 README · 技术栈](GameFrameX.Admin.Unified.Vue/README.zh-CN.md#技术栈)。

## 三套主机：Admin / Client / Hub

一套仓库三套主机，分库部署互不拖累：**Admin API**（20802，管理后台）、**Client API**（20808，游戏客户端登录/支付/配置）、**Hub API**（20806，外部系统 / CI / WebHook）。三者共享 Entity 与 SqlSugar 仓储，依赖只能往下走（`Application.*` / `Core.*` 严禁反向引用宿主）。

### 三个主机最大的差异

| 维度 | Admin API | Client API | Hub API |
|---|---|---|---|
| 路由 | 动态 API（写 Service 自动出接口） | 动态 API | 传统 Controller（`[Route("api/[controller]/[action]")]`） |
| 数据访问 | 经 Application Service → 仓储 | 经 Application Service → 仓储 | Controller 直接注入 `Repository<T>` |
| 复用 Application 层 | 是 | 是 | 否（自己校验） |
| 加新接口 | 写 Service | 写 Service | 建 Controller + 注入仓储 |
| URL 规则 | 去 `Service` 后缀 + camelCase | 去 `Service` 后缀 + camelCase | `Controller` 名 + `Action` 名 |
| 是否拒绝 SuperAdmin | 否（SuperAdmin 绕过所有过滤） | 否 | **是**——Hub 拒绝超管访问 |

> **URL 里严禁出现 `Service` 后缀**。这是新人 100% 会踩的坑——前端按这个约定生成调用，类名一变，前端全炸。

## 身份与作用域

单游戏管理后台，两套身份（各自独立的用户表，登录查找顺序固定）：

| 身份 | 说明 |
|---|---|
| SuperAdmin（平台超管） | 系统级身份，负责全局配置与系统管理，首装向导创建 |
| 管理员 | 日常运营身份，角色权限控制功能，区服范围控制业务数据范围 |

- `ServerId` 是唯一的运营范围：后台与游戏服的通信、查询、写入和回调契约都不依赖租户或应用身份。
- 数据库为单主库：平台表前缀 `system_`、全局定义表前缀 `global_`、业务表不带前缀；没有租户库，也没有按租户或应用的分库路由。
- 公开回调（支付 / 广告 / WebShop）地址只有 `{packageId}` 形态；旧版含租户 / 应用段的地址直接 404，不提供兼容解析。

## 30 个功能模块

按"你会用到的场景"分组，不按目录结构。

**身份与权限**

| 模块 | 干啥 |
|---|---|
| 用户管理 | 管理员账号维护，可绑定角色、数据权限 |
| 菜单管理 | 目录 / 菜单 / 按钮 三级权限 |
| 角色管理 | 角色绑定菜单 + 数据授权范围 |
| 字典管理 | 全局字典 |
| 开放授权 | AccessKey / Secret + HMAC 签名认证（外部接口） |

**平台配置（仅 SuperAdmin 可见）**

| 模块 | 干啥 |
|---|---|
| 全局平台 / 语言 / 渠道定义 | 平台级枚举与多语言基线 |
| 系统配置 | 键值对；高频配置迁入主库 `SystemConfig`（JWT / 密码策略 / 图形验证码） |
| 数据库管理 | 表 / 列 CRUD、库表结构在线管理 |

**系统能力**

| 模块 | 干啥 |
|---|---|
| 在线用户 | 实时列表 + 强制下线，基于 SignalR |
| 公告管理 | 系统通知 + SignalR 实时推送 |
| 文件管理 | 本地存储 + 阿里云 OSS + 腾讯 COS（多 provider） |
| 定时任务 | `ProjectScheduler` 项目自有调度器；内置 / 脚本编译 / HTTP 三类 |
| 邮件 | `GameFrameX.Email.Abstract` 多 Provider |
| 系统接口 | Swashbuckle Swagger；生产默认不挂（需 `Swagger__Enabled=true`） |
| 四类日志 | 操作 / 异常 / 访问 / 数据变更（字段级 Diff 审计），支持 Excel 导出 |
| 缓存管理 | Memory / Redis 统一抽象 |

**游戏后台（76 个 Application.Game 服务）**

| 模块 | 干啥 |
|---|---|
| 游戏账号 / 角色 / 区服 | 玩家账号、角色管理、Docker 容器生命周期 |
| 订单 / 发货 | 多维度筛选；HTTP 调游戏服 API 发道具 |
| 邮件 / 兑换码 | 全服 / 单服邮件；兑换码渠道与投放 |
| Web 商城 | 商品 + 订单 + 分类 |
| 道具 / 商品 | 道具目录、消耗品 / 永久品管理 |
| 公告 / 横幅 | 游戏内 + 登录后公告 |
| 应用版本 / 资源包 | App 版本 + 强制更新 + 资源包版本与历史回滚 |
| 应用配置 | 远程参数、应用校验、客户端 KV |
| 邮件运营 | 模板 + Campaign + 多语言 |
| 广告回调 | TopOn / AdMob / UnityAds 多 provider |
| 游戏服对接 | 玩家注册 / 登录 / 订单回调 |

**集成**

| 集成 | 说明 |
|---|---|
| 微信支付 | JSAPI 下单（直连 / 服务商）+ 支付回调（`Payment.Wechat`） |
| 支付 | 支付宝 / Apple IAP（含 App Store Server API v2）/ Google Play / Xsolla，抽象层 + 多 provider |
| 对象存储 | Local / Tencent COS（多 provider） |
| 邮件 | Tencent SES / SMTP（多 provider） |

**前端框架特性**

- **后端驱动菜单**：菜单、权限、文案 全部由后端控制。前端不写菜单，加菜单要去后端菜单管理里加；前端只负责渲染后端返回的菜单树。
- **JWT 自动续期**：登录拿到的 token 过期前自动加 `X-Authorization`，让后端静悄悄换发，登录一次能爽很久。
- **i18n 完整性门禁**：`pnpm run lint:i18n` 检查 5 语言键完整，缺一个直接 fail。

## 安全基线

不是"建议"，是**默认就生效**的硬约束。

| 威胁 | 应对 |
|---|---|
| 弱密码 | 全项目统一 **Argon2id**（系统用户 / 玩家）；旧 PBKDF2 仅保留 `AppSecretHasher`（高熵随机密钥场景，不需要 Argon2id） |
| SQL 注入 | SqlSugar 全参数化，无字符串拼接 |
| 越权访问 | 软删除过滤 + 角色权限 / 区服范围；SuperAdmin 绕过权限检查但 Hub API 拒绝超管 |
| 重放攻击 | HMAC 签名 + nonce 缓存 + 5 分钟时间偏差 |
| 信息泄露 | Response DTO 必含 Id/RowVersion/CreatedTime；敏感字段（密码哈希 / AccessSecret）**禁止**出现在任何 Response；契约测试守护 |
| 接口变更回潮 | `ThreeHostApiRoutingContractTests` + `AdminEndpointReturnContractTests` + `AdminActionStyleContractTests` + `NamingAbbreviationGuardTests` 防回潮 |

## 数据库

**默认 PostgreSQL**：未显式覆盖时，三个宿主连接 `127.0.0.1:5432/gameframex_admin`，启动需要可达的 PostgreSQL；凭据通过 Npgsql 的 `PGUSER` / `PGPASSWORD` 注入（现有 Compose 默认用户名为 `gameframex`）。共享默认配置在 `GameFrameX.Admin.Unified.Api/GameFrameX.Application/Configuration/Database.json`；数据库兼容范围沿用项目的 SqlSugar provider，本地开发和测试仍可显式使用 SQLite。

- 单主库模型：三个 host 共用一个主库，实体归属由边界规则决定（见上文「身份与作用域」）。
- 2.0 仅面向全新部署：不存在旧版本历史数据，不提供旧库升级、迁移脚本或兼容层；只支持新库初始化。
换库连接串写法（34 种 DbType 速查表，折叠于后端 README 数据库段）与环境变量成对覆盖（`DBTYPE` + `CONNECTIONSTRING`）等部署细节见 [后端 README · 数据库](GameFrameX.Admin.Unified.Api/README.zh-CN.md#数据库默认-postgresql)。

> SQLite 只面向本地开发。生产禁用——并发写入弱、无独立服务进程、备份恢复与运维监控能力不足。

## 演示与上手

| 资源 | 链接 |
|---|---|
| 演示站点（**请勿用于自己的生产环境**） | <https://game.admin.web.vue.alianblank.com> |
| 文档站 | <https://gameframex.doc.alianblank.com> |
| 后端运行手册 | [`GameFrameX.Admin.Unified.Api/README.zh-CN.md`](GameFrameX.Admin.Unified.Api/README.zh-CN.md) |
| 前端运行手册 | [`GameFrameX.Admin.Unified.Vue/README.zh-CN.md`](GameFrameX.Admin.Unified.Vue/README.zh-CN.md) |

## 项目仓库

| 项目 | 用途 | 仓库 |
|---|---|---|
| 本仓库 | Admin / Client / Hub 三 host 单仓库（Cron 化） | [GameFrameX/Admin](https://github.com/GameFrameX/Admin) |
| 客户端接口（独立仓库） | 早期拆分；现统一在本仓库 | [GameFrameX.Admin.Client.Api](https://github.com/GameFrameX/GameFrameX.Admin.Client.Api) |
| 后台管理接口（付费源码） | 历史命名 | [GameFrameX.Admin.Web.Api](https://github.com/GameFrameX/GameFrameX.Admin.Web.Api) |
| 后台 Web 页面（付费源码） | 历史命名 | [GameFrameX.Admin.Web.Vue](https://github.com/AlianBlank/GameFrameX.Admin.Web.Vue) |

## 发布与部署

```bash
docker compose up -d --build
# 内置 PostgreSQL + Admin(20802) + Client(20808) + Hub(20806) + 前端(20800)，起完等 healthcheck 变绿（前端容器与 dev server 同抢 20800，互斥）
```

生产也可改用 Admin 独立栈（[`docker-compose.admin.yml`](docker-compose.admin.yml)）：自带 PostgreSQL + 三 API 宿主、healthcheck 固定启动顺序，详见 [Admin 独立栈](#admin-独立栈docker-composeadminyml)。

单容器 `docker run`、环境变量成对覆盖（半套覆盖启动期直接报错）等细节见 [后端 README · 部署](GameFrameX.Admin.Unified.Api/README.zh-CN.md#部署)。

## 开发与贡献

想加一个新 CRUD 服务？看 [`GameFrameX.Admin.Unified.Api/README.zh-CN.md` → 加一个新 CRUD 服务](GameFrameX.Admin.Unified.Api/README.zh-CN.md)。Admin API 只要实现 `IDynamicApiController` 就自动有 REST 端点（Page / Add / Update / Get / List / Delete 六个），无需手写 Controller。

CI 门禁（防回潮）：

- `ThreeHostApiRoutingContractTests` — 三 host 路由 / 谓词 / 参数绑定 / 错误码语义域
- `AdminEndpointReturnContractTests` — Response DTO 契约
- `AdminActionStyleContractTests` — Admin action 写法规范
- `NamingAbbreviationGuardTests` + `NamingAbbreviationBaseline.baseline.txt` — 全系统禁业务缩写

## 功能预览

### 平台管理（SuperAdmin）

![登录页](doc/img/1.png)
![主控台](doc/img/2.png)
![菜单管理](doc/img/3.png)
![参数配置](doc/img/4.png)
![字典管理](doc/img/5.png)
![任务调度](doc/img/6.png)
![缓存管理](doc/img/8.png)
![开放接口](doc/img/11.png)
![验证码配置](doc/img/12.png)
![库表管理](doc/img/14.png)

### 核心运营功能（中英双语对照）

登录后的 5 个核心运营页面。同一页面在中英文界面语言下的实际效果（右上角语言切换器实时切换，无需刷新）：

| 功能 | 简体中文 | English |
|------|----------|---------|
| 远程配置 | ![远程配置-中文](doc/img/15.png) | ![Remote Config-EN](doc/img/16.png) |
| 版本更新 | ![版本更新-中文](doc/img/17.png) | ![Version Update-EN](doc/img/18.png) |
| 分包管理 | ![分包管理-中文](doc/img/19.png) | ![Package Management-EN](doc/img/20.png) |
| 支付配置 | ![支付配置-中文](doc/img/21.png) | ![Payment Config-EN](doc/img/22.png) |
| 广告回调验签 | ![广告回调验签-中文](doc/img/23.png) | ![Ad Callback-EN](doc/img/24.png) |

## 生态架构

GameFrameX 由以下仓库组成：构建期工具链生成协议与配置代码，运行时由游戏客户端、游戏服务器与运营后台协作。

```mermaid
%%{init: {"flowchart": {"curve": "linear", "nodeSpacing": 30, "rankSpacing": 50}}}%%
flowchart TB
    subgraph Toolchain["Build-time toolchain"]
        direction TB
        Luban["luban<br/>Luban fork"] -- "Luban.dll · daily sync" --> Config["Config<br/>Excel tables"]
        Tools["Tools<br/>ProtoExport"] -- "ProtoExport.dll · weekly sync" --> Protobuf["Protobuf<br/>proto3 definitions"]
        FairyGUI["FairyGUIProject<br/>UI source"]
    end
    subgraph Runtime["Runtime"]
        direction TB
        subgraph Clients["Game clients"]
            direction TB
            Unity["Unity<br/>Unity 2019.4.40+ · C#"]
            Godot["Godot<br/>Godot 4.7 · C#"]
            Cocos["CocosCreator<br/>Cocos 3.8 · TS"]
            Laya["LayaBox<br/>LayaAir · TS"]
        end
        subgraph Backend["Backend"]
            direction TB
            Admin["Admin<br/>Admin · Client · Hub API"]
            subgraph GameServers["Game servers"]
                direction TB
                Server["Server<br/>NuGet framework"]
                ServerSource["Server.Source<br/>source framework"]
            end
        end
    end
    subgraph Infrastructure["Infrastructure"]
        direction TB
        subgraph Storage["Storage"]
            direction TB
            Mongo[("MongoDB<br/>game servers")]
            Postgres[("PostgreSQL<br/>Admin")]
        end
        subgraph Libraries["Base libraries · NuGet"]
            direction TB
            Foundation["Foundation<br/>.NET base libraries"]
            SuperSocket["SuperSocket<br/>socket framework"]
        end
    end
    Toolchain -- "generated code · config data · UI packages" --> Runtime
    Clients -- "TCP / WebSocket / HTTP" --> Backend
    Admin -- "HTTP management API" --> GameServers
    Runtime -- "data storage · NuGet packages" --> Infrastructure
```

### 核心项目

| 项目 | 作用 | 技术栈 | 产物与对接 |
|------|------|------|------|
| [Unity](https://github.com/GameFrameX/GameFrameX.Unity) | Unity 客户端工程：从 GameFrameX UPM 源按需组装 90+ 框架组件，HybridCLR 热更新，内置登录、背包、房间等示例 | Unity 2019.4.40+, HybridCLR, YooAsset, FairyGUI, UniTask | 消费 Protobuf / Config / FairyGUIProject 产物；TCP 29100 + HTTP 28080 连 Server，HTTP 20808 连 Admin Client API |
| [Server](https://github.com/GameFrameX/GameFrameX.Server) | Actor 模型游戏服务器：Apps 持久化状态层与 Hotfix 可热更逻辑层严格分离，支持单进程与多进程部署 | .NET 10, MongoDB, Docker | 监听 TCP 29100 / WebSocket 29110 / HTTP 28080；为 Admin 提供邮件、发道具、玩家管理等 HTTP 管理接口 |
| [Admin](https://github.com/GameFrameX/GameFrameX.Admin) | 单游戏运营后台：Admin（20802）/ Client（20808）/ Hub（20806）三个 host + Vue 管理端，覆盖区服、公告、邮件、订单支付、远程配置、在线运营 | .NET 10, SqlSugar, PostgreSQL, Vue 3.5, PrimeVue | 按区服 `HttpManageUrl` 调用 Server；Client API 为游戏客户端提供全局信息、登录与支付回调 |
| [luban](https://github.com/GameFrameX/luban) | Luban 配置工具的 GameFrameX 分支：合入官方 v5.1.0，增加 `gameframex` 表导入器与 `cs-dotnet-json` / `cs-dotnet-bin` 等生成目标 | .NET 10, Scriban | 发布 Luban tar.gz 与 Docker 镜像；每日同步进 Config 的 `Tools/` |
| [Config](https://github.com/GameFrameX/GameFrameX.Config) | 配置表仓：Excel 数据表 + schema + 本地化表，一键脚本生成前后端代码与数据 | Excel, Luban | `gen-client-*` → Unity; `gen-server-json` → Server; `gen-server-bin` → Server.Source; `gen-godot-json` / `gen-cocos-json` / `gen-laya-json` → Godot / CocosCreator / LayaBox |
| [Protobuf](https://github.com/GameFrameX/GameFrameX.Protobuf) | 统一网络协议定义：proto3，按文件名中的数字模块 ID 组织消息与错误码（正数为客户端↔服务器，负数为服务器内部） | proto3 | `Proto2CsExport_Server` → Server; `Proto2CsExport_Client` → Unity; `Proto2CsExport_Godot` / `Proto2TsExport_CocosCreator` / `Proto2TsExport_LayaBox` → 其他客户端；每次 push 由 CI 发布六种语言的 Release |
| [Tools](https://github.com/GameFrameX/GameFrameX.Tools) | ProtoExport 协议代码生成器：C# / TypeScript / C++ / Lua / Go 五种语言，提供 CLI、Avalonia GUI 与 Docker 三种形态 | .NET 10, Avalonia 12 | `ProtoExport.dll` 每周同步进 Protobuf 的 `Tools/`；Docker 镜像 `gameframex/gameframex-tools` |

### 周边系统

| 项目 | 作用 | 技术栈 | 产物与对接 |
|------|------|------|------|
| [Foundation](https://github.com/GameFrameX/GameFrameX.Foundation) | 模块化 .NET 类库合集：本地化、JSON、命令行参数、日志、HTTP、加密、哈希、ORM 基类实体、幂等性 | .NET | 以 NuGet 包被 Server、Server.Source、Admin、Tools 引用 |
| [SuperSocket](https://github.com/GameFrameX/GameFrameX.SuperSocket) | SuperSocket 的 GameFrameX 分支：.NET 10 构建目标、依赖注入支持、面向弱网游戏流量的 KCP / ReliableSession | .NET 10 | NuGet：Server（ClientEngine）、Server.Source（Server / Kcp / Udp / WebSocket） |
| [Server.Source](https://github.com/GameFrameX/GameFrameX.Server.Source) | 框架层以源码形式放在仓内的服务器版本：服务发现、跨进程 RemoteMessaging（TCP / KCP）、多进程部署 | .NET 10, MongoDB, Docker | 接收 Config `gen-server-bin` 产物；`docker-compose.multi.yml` 多进程部署 |
| [Godot](https://github.com/GameFrameX/GameFrameX.Godot) | Godot .NET 客户端：可复用运行时模块、编辑器插件、热更新程序集 | Godot 4.7, C# | Config `gen-godot-json`, Protobuf `Proto2CsExport_Godot`；TCP 29100 / WebSocket 29110 连 Server |
| [CocosCreator](https://github.com/GameFrameX/GameFrameX.CocosCreator) | Cocos Creator 客户端，以 Unity 版为基准迁移 | Cocos Creator 3.8, TypeScript | `npm run gen:proto` / `gen:config` 调用 Protobuf / Config 脚本；WebSocket 连 Server |
| [LayaBox](https://github.com/GameFrameX/GameFrameX.LayaBox) | LayaBox 客户端 | LayaAir, TypeScript | Config `gen-laya-json`, Protobuf `Proto2TsExport_LayaBox`；WebSocket 连 Server |
| [FairyGUIProject](https://github.com/GameFrameX/GameFrameX.FairyGUIProject) | FairyGUI 编辑器工程：所有游戏界面的设计源文件 | FairyGUI Editor | 发布 UI 包到 Unity `Assets/Bundles/UI`，代码到 `Assets/Hotfix/UI/FairyGUI/` |

## 文档与资源

- 项目文档站：<https://gameframex.doc.alianblank.com>
- 后端运行手册（详细）：[`GameFrameX.Admin.Unified.Api/README.zh-CN.md`](GameFrameX.Admin.Unified.Api/README.zh-CN.md)
- 前端运行手册（详细）：[`GameFrameX.Admin.Unified.Vue/README.zh-CN.md`](GameFrameX.Admin.Unified.Vue/README.zh-CN.md)
- Issue 反馈：[GitHub Issues](https://github.com/GameFrameX/Admin/issues)
- 客户端 / 后台 / Web 三仓库：见 [项目仓库](#项目仓库)

## 社区与支持

[![GitHub](https://img.shields.io/badge/GitHub-181717?style=for-the-badge&logo=github&logoColor=white)](https://github.com/GameFrameX/gameframex)
[![Discord](https://img.shields.io/badge/Discord-5865F2?style=for-the-badge&logo=discord&logoColor=white)](https://discord.gg/VDWUjWMDw9)
[<img src="https://cdn.jsdelivr.net/npm/devicon@2/icons/linkedin/linkedin-original.svg" height="28" alt="LinkedIn" />](https://www.linkedin.com/in/alianblank)
[![Reddit](https://img.shields.io/badge/Reddit-FF4500?style=for-the-badge&logo=reddit&logoColor=white)](https://www.reddit.com/r/GameFrameX/)
[![X](https://img.shields.io/badge/X-000000?style=for-the-badge&logo=x&logoColor=white)](https://x.com/alian_blank)
[![YouTube](https://img.shields.io/badge/YouTube-FF0000?style=for-the-badge&logo=youtube&logoColor=white)](https://www.youtube.com/channel/UCD9QhSFJ5xZkn5NTSV-DVAw)
[![Bluesky](https://img.shields.io/badge/Bluesky-0285FF?style=for-the-badge&logo=bluesky&logoColor=white)](https://bsky.app/profile/alianblank.bsky.social)
[![Bilibili](https://img.shields.io/badge/Bilibili-00A1D6?style=for-the-badge&logo=bilibili&logoColor=white)](https://www.bilibili.com/video/BV1yrpeepEn7)
[![Gitee](https://img.shields.io/badge/Gitee-C71D23?style=for-the-badge&logo=gitee&logoColor=white)](https://gitee.com/GameFrameX/gameframex)
![QQ](https://img.shields.io/badge/QQ-467608841%2F233840761-EB1923?style=for-the-badge&logo=qq&logoColor=white)

## 更新日志

发布记录见 [GitHub Releases](https://github.com/GameFrameX/Admin/releases)。

## 开源协议

详见 [LICENSE.md](LICENSE.md) 文件。

<!--
EN: See [LICENSE.md](LICENSE.md) for license information.
zh-CN: 详见 [LICENSE.md](LICENSE.md) 文件。
zh-TW: 詳見 [LICENSE.md](LICENSE.md) 檔案。
ja: 詳しくは [LICENSE.md](LICENSE.md) をご参照ください。
ko: 자세한 내용은 [LICENSE.md](LICENSE.md) 파일을 참조하세요.
-->
