# AGENTS

GameFrameX Admin is handled as one integrated front-end/back-end project. This file is the single root instruction entry for Codex, Claude Code, and other agents that read `AGENTS.md`.

## 工作区总则（无例外）

- 本项目所有任务一律只使用当前主工作区 `/Users/blank/Documents/GithubWorks/GameFrameX/Admin`：开发、构建、测试、验收、联调与文档都在这里进行。
- 禁止创建或使用任何额外的 Git worktree，包括 Orca `new-child`、`new-top-level`，以及临时测试和验收用的工作区；没有任务类型例外。
- 禁止使用 SQLite 进行测试（2026-12-28 起，无例外）：`dotnet test`、e2e 独占栈、空库初始化与任何验收性运行一律以 PostgreSQL 为库——使用独占的一次性 PG 容器（随机回环端口，`GFX_TEST_PG_CONNECTION_STRING` 只指向它，禁止指向业务库），结束后销毁；PostgreSQL 专属用例不得以「跳过」结案。没有 docker 或 PG 不可用时，把该项明确列为未测并写明原因，不得退回 SQLite。
- 对主工作区的写入必须串行协调：同一时刻只有一个写入者，动手前先在事项或群里声明，完成后再交接。
- 推送与部署仍需单独授权，不随本地合入发生：本地合入 `main` 不等于可以 push 或触发部署。

## 业务实现唯一性（强制）

- 同一业务功能只允许一套权威实现。新增前先检索现有入口、服务、调用方和测试，优先复用或扩展已有实现。
- 协议、鉴权或渠道确有差异时，入口只做必要的适配，共用业务规则、状态流转和持久化逻辑。禁止复制业务流程或增加兼容别名。
- 替换时同步迁移调用方、契约、测试和文档，移除旧入口、重复实现与无用依赖。验证旧路径已不可用、新路径行为正确、鉴权隔离和幂等性未退化，并检索残余引用，禁止新旧写法并存。

## 接口 DTO 命名（强制）

- 新增及重构的业务接口 DTO 统一按 `模块名 + 操作名 + Request/Response` 使用 PascalCase 命名。模块名采用完整业务名，操作名表达对外业务动作，省略 `Async` 和 HTTP 动词。示例为 `GamePlayerOrderCreateRequest`、`GamePlayerOrderCreateResponse`、`GamePlayerOrderPageRequest`、`GamePlayerOrderDetailResponse`。
- 模块名在前，不使用 `CreateGamePlayerOrderRequest`、`PageGamePlayerOrderEntityRequest`、`GamePlayerOrderResponse` 等倒序、混入持久化类型或缺少操作名的写法。每个 C# 顶层 DTO 独立成文件，文件名与类型名一致。
- 通用分页容器、主键请求和操作回执直接复用。`Dto/` 中的嵌套模型以内容名替代操作名，保留方向后缀，如 `GamePlayerOrderRoleOptionResponse`。内部快照放在 `Dto/` 之外，如 `GamePlayerOrderRewardSnapshot`。相同契约由多个动作共用时采用准确的公共操作名，禁止为改名复制模型。
- 后端契约是命名来源。接口变更同步刷新 OpenAPI、重新生成前端客户端并更新调用方和契约测试。禁止手改生成类型或另建同义别名。第三方固定协议字段遵循外部契约。

## HTTP 接口注册（强制）

- 健康检查是唯一例外。除此之外，全项目（含测试和模拟服务）禁止以编程方式显式绑定 API 路径与处理函数，适用于所有 HTTP 请求方法，包括自定义方法。禁止使用 `MapGet`、`MapPost`、`MapPut`、`MapPatch`、`MapDelete`、`MapMethods`、`Map` 等方式注册接口，也禁止通过路由分组、循环、动态拼接或封装扩展方法间接注册。
- 除健康检查外，接口统一通过 MVC Controller 或项目既有的 `IDynamicApiController` 机制声明，由 `app.MapControllers()` 统一映射。特殊鉴权、验签和审计需求通过特性、过滤器或中间件处理，不得另设显式注册入口。

## Code Roots

- `GameFrameX.Admin.Unified.Api/` — .NET backend
- `GameFrameX.Admin.Unified.Vue/` — Vue frontend

## Positioning (2.0)

Single-game operations console (Admin / Client / Hub hosts + Vue console) — not a SaaS multi-tenant platform; Application membership and action grants control access to each `ApplicationId`. Server-scoped operations further restrict `ServerId` to that application. Deployment entries: root `docker-compose.yml` (unified stack incl. the frontend) and `docker-compose.admin.yml` (Admin-independent stack: own PostgreSQL + three API hosts, no frontend container; healthcheck order `pg` → `admin-web` → `admin-client` / `admin-hub`; never `depends_on` the game-server compose and never shares its volumes).

## Required Reading

- Before reading or changing code, first read `gfx-doc/agent-handbook/INDEX.md` (the gitignored `gfx-doc` symlink is not part of the clone; when it is unavailable in the main workspace, read `${GFX_VAULT:-$HOME/Documents/ObsidianWork/GameFrameX}/Admin/gfx-doc/agent-handbook/INDEX.md`).
- For business state/rules, read `gfx-doc/state/INDEX.md` (same Vault fallback when `gfx-doc` symlink is absent).
- For active specs/plans/reviews, read `gfx-doc/dev/index.md` (same Vault fallback when `gfx-doc` symlink is absent).
- For frontend UI, layout, components, operational interactions, and UI acceptance, read root `DESIGN.md` (resolve from any subdirectory via `"$(git rev-parse --show-toplevel)/DESIGN.md"`; login-page-specific visual contract lives in `GameFrameX.Admin.Unified.Vue/DESIGN.md`).

## Core Commands

Build / run / 前端脚本见 `gfx-doc/agent-handbook/INDEX.md` 的 Build & Run;命令只在 handbook 一处维护,避免双份漂移。
测试命令必须按「工作区总则」的 PostgreSQL 规则运行：handbook 里不带 `GFX_TEST_PG_CONNECTION_STRING` 的 `dotnet test` 会退回 SQLite，不作为验证证据。

## Non-Negotiables

- Treat the repo as one integrated project. Do not recreate separate Api/Vue document systems.
- Root `gfx-doc/` is the only code-side document system.
- Keep `AGENTS.md`, `CLAUDE.md`, `DESIGN.md`, and `gfx-doc` as root-level entry points only.
- Use SqlSugar patterns in backend work; do not introduce Entity Framework.
- `全局配置` is SuperAdmin-only; admin-facing business features belong under admin-visible business menus. Platform actions require their own platform authorization.
- Prefer existing local patterns and generated API clients before adding new abstractions.
- New or structurally modified frontend pages/components MUST follow root `DESIGN.md` (preserving PrimeVue 4.5.5 Aura, PrimeFlex 4.0.0, 11-shade brand blue `50–950` with `500 = #03538F`, `.dark` theme, and forbidding §15 red lines); legacy pages align progressively when touched rather than requiring bulk rewrites.
- Any change affecting user-visible behavior MUST be verified by real browser end-to-end (see **Verification Standard** below). Compile-only or API-only (curl/fetch) verification is NOT acceptable as the sole evidence for such changes.

## Verification Standard

**Scope — what triggers real-browser verification:**
Any change a user can see or click must be verified in a real browser before reporting done:
- Frontend pages, components, routes, menus, permissions visible in the UI.
- Backend changes whose effect is observed through the UI: logs/audit/observability pages, menus, reports, exports, any API consumed by a page.
- Log/monitor/audit write paths (e.g. `DatabaseLoggingWriter`): the row must be confirmed rendered on its frontend page, not only present in the DB.

**What counts as real-browser verification:**
- Drive the actual Vue app (default dev server `http://127.0.0.1:20800`, hash router) with the e2e suite under `GameFrameX.Admin.Unified.Vue/e2e/` (Playwright, `channel: 'msedge'` launches system Edge — no manual CDP/browser step; run `pnpm run test:e2e` from the Vue root).
- Perform real interactions (form login, navigate by real menu), prove the page's real API fired (route recorder), then assert the DOM renders the expected data (account, server selection, the row/field under test).
- Evidence lands automatically under `GameFrameX.Admin.Unified.Vue/e2e/.e2e/`: per-test artifacts in `results/<test>/` (explicit `shot(page, 'label')` screenshots + trace.zip on failure), plus `report.json` and the HTML report in `report/` (`pnpm run test:e2e:report`). Use the `shot()` helper from `e2e/tests/helpers.ts` for explicit proof shots.
- For UI/interaction changes, real-browser verification must also check applicable items in root `DESIGN.md` §16 (light/dark token compliance, `th`/`tbody`/`td` numeric & ID alignment, form validation/required markers, dangerous-operation confirmation tiers, and responsive/accessibility baselines).

**What is NOT sufficient on its own:**
- 任何以 SQLite 为库的测试运行，包括未设置 `GFX_TEST_PG_CONNECTION_STRING` 的 `dotnet test`。
- `dotnet build` / `dotnet test` passing.
- Raw HTTP (`curl`/`fetch`) hitting the API and checking the JSON.
- Direct SQL `SELECT` on the DB.
These are allowed as supplementary checks, but a user-visible change still requires the browser-level assertion above. Backend-only/internal-path changes (no UI surface) may stop at compile + API/DB checks.

**Existing harness:**
- `GameFrameX.Admin.Unified.Vue/e2e/` — Playwright regression suite using system Edge. The app has one shell: ordinary admin sees nine roots (总览、区服、内容运营、在线运维、玩家、商业化、C 端交付、审计、系统); superadmin sees the same nine roots plus the protected system groups (superadmin navigation lists every enabled menu). `auth.setup.e2e.ts` / `superadmin.setup.e2e.ts` create separate storage states through real form login; `admin-stack.ts` holds the isolated-stack guard and response-envelope readers; the admin account and its `sys_admin` non-superadmin menu grants now come from the first-install seed bootstrap (`GAMEFRAMEX_ADMIN_INITIAL_ACCOUNT`/`_PASSWORD`), so no active role/grant API call is made by the suite. The merge reviewer account is created through the real 账号管理 UI and its password reset through the row action menu. Page navigation uses rendered sidebar DOM and real clicks through `helpers.ts` `navigateByMenu`; login lands on 运营首页 (`/dashboard/home`). `modules/single-shell.e2e.ts` has one case per root/session (11 total), with `actions: true` (C404: 区服组计数含开服/合服两个向导流程页，通用 CRUD 探针经 `skipLeaves` 跳过，写路径由 `game-area-provision.e2e.ts` / `game-area-merge.e2e.ts` 专属用例覆盖); `modules/menu-inventory.e2e.ts` asserts the exact nine/two root sets. `module-coverage.ts` records page requests and sweeps every leaf: search/reset payloads, real Select/AutoComplete choices, details, edit echo, delete confirmation/cancel, and add-dialog validation. Per-leaf coverage is written to annotations. `scheduler-retention.e2e.ts` covers 任务调度内置作业可见/手动执行运行态、超期日志留存消失与定时任务 admin 增删改（C404）。 `crud-roundtrips.e2e.ts` has 20 entity roundtrips (create → edit-submit/echo → delete) plus the F2 ad-callback package-binding closure, with exceptions documented in its header and fields filled in control order. `server-selector.e2e.ts` covers global/local server selection, request payload and DOM, reload persistence, and delayed-response isolation. Other files cover login failure, landing/logout, appearance, log pages/search/export, and both directions of the admin/superadmin visibility boundary. `client-api-protocol.e2e.ts` proves the C406 single-game Client.Api protocol (startup endpoint reachable without scope headers, legacy tenant/app headers ignored; the protocol version header check was removed on 2026-12-27); `e2e-integration-checks.e2e.ts` carries the C406 acceptance assertions (login form fields, renamed pages + renamed APIs, wire hygiene across pages, log columns without TenantId, single-packageId callback URL shape, Hub machine-channel HMAC with legacy headers ignored, bootstrapped-admin first login with nine roots, ad-callback package selection/echo with the single-{packageId} URL form, and cross-package key rejection with missing-packageId 404). Run `pnpm run test:e2e tests/<file>.e2e.ts`, optionally `-g "<组名>"`; update the CRUD matrix for new CRUD pages and the module/inventory expectations for new menus. Independent static checks are `pnpm exec tsc --noEmit -p e2e/tsconfig.json` and `pnpm exec eslint -c e2e/eslint.config.mjs e2e/tests`.
- `GameFrameX.Admin.Unified.Vue/src/**/*.test.ts` — unit / component suite (Vitest 3 + jsdom + @vue/test-utils, since 2026-10-20; covers pure-logic utilities like `cursorPager` / `commandForm` / `notifyUrl` / `pageServer` / `http/shared.resolveResponseMessage`, plus a component convention reference at `src/components/form-label/index.test.ts`). Run via `pnpm run test:unit` (CI) / `test:unit:watch` (dev watch) / `test:unit:coverage` (v8 coverage). New pure-logic helpers: write a colocated `*.test.ts` next to the source; new Vue components: mirror `form-label/index.test.ts` (`mount` + `injected provider` + slot text).
When a user-visible change is reported done without browser evidence, treat the report as incomplete and run the browser check before claiming success.

## Issue / Task Creation
When creating GitHub issues or Linear tasks for this project:

- **Never put a priority prefix in titles.** Express priority only via `P0`/`P1`/`P2`/`P3` labels (GitHub) plus the native Linear priority field (`P0` -> `urgent`, `P1` -> `high`, `P2` -> `medium`, `P3` -> `low`).
- Put scope at the start of the title, e.g. `后端：修复应用配置作用域` or `前端：修复应用配置页面`. For work that genuinely spans both sides as one unit, use `全栈` or `前后端`.
- If the target repository does not have the priority label yet, create it before creating the issue.
- If the user specifies a priority, use it. Otherwise default ordinary feature work to `P2`; data boundary, permission, security, cross-frontend/backend contract, or user-visible production-impact work defaults to `P1`.
- Automation triage keeps a fallback query for open tasks missing priority metadata, such as GitHub `is:issue is:open -label:P0 -label:P1 -label:P2 -label:P3`, fixing metadata before scheduling execution.

经确认后写入：待办 → `gfx-doc/backlog.md`；关键决策 → `gfx-doc/decisions/`；经验教训 → `gfx-doc/lessons/`。
