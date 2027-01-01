---
version: "1.0"
name: GameFrameX Admin
description: "GameFrameX Admin 全后台游戏运营控制台中文设计规范（基于 PrimeVue 4.5.5 Aura + PrimeFlex 4.0.0 + 11 阶品牌蓝 50–950 且 500 为 #03538F + 亮暗双主题）"
colors:
  primary-50: "#f2f6f9"
  primary-100: "#c3d6e4"
  primary-200: "#93b5cf"
  primary-300: "#6394ba"
  primary-400: "#3374a4"
  primary-500: "#03538f"
  primary-600: "#03477a"
  primary-700: "#023a64"
  primary-800: "#022e4f"
  primary-900: "#012139"
  primary-950: "#011524"
  surface-content: "var(--p-content-background)"
  surface-border: "var(--p-content-border-color)"
  surface-hover: "var(--p-content-hover-background)"
  text-primary: "var(--p-text-color)"
  text-muted: "var(--p-text-muted-color)"
  desk-paper: "color-mix(in srgb, var(--p-content-background) 90%, var(--p-primary-400))"
  desk-grid: "color-mix(in srgb, var(--p-primary-200) 38%, transparent)"
  desk-grid-major: "color-mix(in srgb, var(--p-primary-200) 62%, transparent)"
  chart-series-0: "#03538f"
  chart-series-1: "#968AF5"
  chart-series-2: "#FEC279"
  chart-series-3: "#36C78B"
  chart-series-4: "#E790E8"
  chart-series-5: "#F97316"
typography:
  page-title:
    fontFamily: "-apple-system, BlinkMacSystemFont, 'Segoe UI', 'PingFang SC', 'Hiragino Sans GB', 'Microsoft YaHei', sans-serif"
    fontSize: "22px"
    fontWeight: 800
    lineHeight: 1.25
  section-title:
    fontFamily: "-apple-system, BlinkMacSystemFont, 'Segoe UI', 'PingFang SC', 'Hiragino Sans GB', 'Microsoft YaHei', sans-serif"
    fontSize: "16px"
    fontWeight: 600
    lineHeight: 1.4
  body:
    fontFamily: "-apple-system, BlinkMacSystemFont, 'Segoe UI', 'PingFang SC', 'Hiragino Sans GB', 'Microsoft YaHei', sans-serif"
    fontSize: "14px"
    fontWeight: 400
    lineHeight: 1.5
  caption:
    fontFamily: "-apple-system, BlinkMacSystemFont, 'Segoe UI', 'PingFang SC', 'Hiragino Sans GB', 'Microsoft YaHei', sans-serif"
    fontSize: "12px"
    fontWeight: 400
    lineHeight: 1.4
  mono:
    fontFamily: "ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, 'Liberation Mono', 'Courier New', monospace"
    fontSize: "13px"
    fontWeight: 400
    lineHeight: 1.5
spacing:
  xs: "4px"
  sm: "8px"
  md: "12px"
  lg: "16px"
  xl: "24px"
  aside-expanded: "220px"
  aside-collapsed: "64px"
  topbar-height: "50px"
rounded:
  content: "var(--p-content-border-radius)"
  control: "6px"
  dialog: "12px"
motion:
  aside-collapse:
    duration: "250ms"
    timingFunction: "ease"
  press-feedback:
    duration: "120ms"
    timingFunction: "ease-out"
---

# GameFrameX Admin 设计规范（DESIGN.md）

> **一句话定位**：面向游戏运营、GM 与独立开发者的单壳高信噪比控制台设计规范。所有规则以当前仓库真实源码、PrimeVue 4.5.5 Aura 语义令牌与 `gfx-doc/dev/frontend-admin/spec.md` 为真源，服务于人类开发与 AI 编码/验收闭环。

## 元信息、真源边界与参考来源

### 1) 真源优先级、维护边界与三环境双向定位

- **文档层级**：
  - 本文件（源码仓根目录 `DESIGN.md`）是 **GameFrameX Admin 全控制台** 的视觉、布局、组件、交互与 AI 验收统一规范，由 `gfx-doc` 变更 `C417` 登记维护。
  - `GameFrameX.Admin.Unified.Vue/DESIGN.md`（配套 `GameFrameX.Admin.Unified.Vue/PRODUCT.md`）为 **登录门面子契约**，仅规范 `GameFrameX.Admin.Unified.Vue/src/views/public/login/` 的「纸面剧作卡」特化视觉装置（三张图纸插画、四角注册标记、盖章动效），在令牌、对比度与无障碍纪律上与本文件一致。
- **跨仓与无软链双向定位（可移植约定，不写死临时工作区路径）**：
  - **环境 1 · 无 `gfx-doc` 软链的主工作区检出（如新克隆；或从前端子目录 `GameFrameX.Admin.Unified.Vue/` 出发）**：
    - 定位本仓根规范：`REPO_ROOT="$(git rev-parse --show-toplevel)"` → `"$REPO_ROOT/DESIGN.md"`（登录门面子契约：`"${REPO_ROOT}/GameFrameX.Admin.Unified.Vue/DESIGN.md"`）；
    - 定位外仓 `gfx-doc`：`gfx-doc` 在仓库根 `.gitignore` 内、新克隆的主工作区默认无软链；先检查 `"$REPO_ROOT/gfx-doc"`，若不存在则按约定 Vault 根目录 `${GFX_VAULT:-$HOME/Documents/ObsidianWork/GameFrameX}/Admin/gfx-doc/` 访问 `agent-handbook/INDEX.md`、`dev/index.md`、`dev/frontend-admin/spec.md` 与 `backlog.md`。
  - **环境 2 · 主工作树（合并前后）**：
    - 合并后：主工作树根同时具备 `DESIGN.md` 与 `gfx-doc` 软链，直接相对引用即可双向直达；
    - 合并前（`main` 尚未落入根 `DESIGN.md` 时）：经主工作树 `gfx-doc/backlog.md` → 对应活跃变更 `change.md` 查询目标分支，或执行 `git show <branch>:DESIGN.md` 查看目标分支的根 `DESIGN.md`（不为此另开 worktree）。
  - **环境 3 · Vault `gfx-doc` 目录（`GameFrameX/Admin/gfx-doc/`）**：
    - 合并后：按 `.gfx-project.json`（`project_root: "GameFrameX/Admin"`）映射至本地代码仓根 `${GFX_CODE:-$HOME/Documents/GithubWorks/GameFrameX}/Admin/DESIGN.md` 与 `GameFrameX.Admin.Unified.Vue/DESIGN.md`；
    - 合并前：若主工作树尚未合入，从对应活跃变更 `change.md` / 交付记录中查询目标分支，再到代码仓用 `git show <branch>:DESIGN.md` 查看（不另开 worktree）。
- **冲突裁决优先级（高 → 低）**：
  1. **源码实际实现与自动化门禁**：`GameFrameX.Admin.Unified.Vue/src/theme/*`、`GameFrameX.Admin.Unified.Vue/src/main.ts`、`GameFrameX.Admin.Unified.Vue/src/components/*`、`GameFrameX.Admin.Unified.Vue/scripts/check-frontend-standards.mjs`、`GameFrameX.Admin.Unified.Vue/eslint.config.mjs`。
  2. **工程规格与架构决策**：`AGENTS.md`、`gfx-doc/dev/frontend-admin/spec.md`、`gfx-doc/decisions/*`。
  3. **本文件 `DESIGN.md`**：全局 UI 设计、交互模式与验收检查项。
  4. **`GameFrameX.Admin.Unified.Vue/DESIGN.md`**：仅限登录门面页面的特化视觉细则。
- **维护责任与同步触发**：前端架构与设计负责人维护；每次变更品牌色板（`GameFrameX.Admin.Unified.Vue/src/theme/brand.ts`）、图表色板（`GameFrameX.Admin.Unified.Vue/src/theme/colors.ts`）、断点（`GameFrameX.Admin.Unified.Vue/src/theme/breakpoints.scss`）、z-index（`GameFrameX.Admin.Unified.Vue/src/theme/z-index.scss`）、全局样式覆写（`GameFrameX.Admin.Unified.Vue/src/theme/primevue-overrides.scss`）、布局壳层（`GameFrameX.Admin.Unified.Vue/src/layout/splitter/`）或共享组件契约（`SearchForm`/`CrudDataTable`/`BaseEditDialog`/`FormLabel`/`FieldHelp`/`AppConfirmDialog`/`ServerSelector`）时，必须在同一变更内同步本文件与 `gfx-doc/dev/frontend-admin/spec.md`。
- **适用范围（新建强制，存量渐进）**：
  - **强制遵循**：所有新建页面、新建弹窗/抽屉、新建共享组件，以及进行结构性改造的功能区块。
  - **存量渐进对齐**：不要求一次性批量重构存量历史页面；每次触碰存量页面修缺陷或增改字段时，顺手收敛触及区块内的硬编码色值、遗留 PrimeFlex 3 类、缺失 `numeric: true`、危险确认不足与 Tailwind 假类名。

### 2) 当前仓库技术栈真源快照（声明范围 vs 锁定版本）

基于 `GameFrameX.Admin.Unified.Vue/package.json`（声明范围，`packageManager: "pnpm@11.5.2"`）、`GameFrameX.Admin.Unified.Vue/pnpm-lock.yaml`（权威锁定解析版本）、`GameFrameX.Admin.Unified.Vue/src/main.ts` 与决策 `gfx-doc/decisions/2026-10-20-primevue-version-lock.md` 核实（仓内历史残留 `GameFrameX.Admin.Unified.Vue/package-lock.json` 版本滞后且不含 `primelocale`/`chart.js`/`quill`，**不作为权威锁文件**）：

| 维度 | 依赖包 | `package.json` 声明范围 | `pnpm-lock.yaml` 锁定解析版本 | 硬约束 |
|---|---|---|---|---|
| 核心框架 | `vue` / `vite` / `typescript` / `pinia` / `vue-router` | `^3.5.44` / `^6.4.4` / `^5.3.2` / `^3.0.4` / `^5.4.0` | `3.5.44` / `6.4.4` / `5.3.2` / `3.0.4` / `5.4.0` | `<script setup lang="ts">`，组件 PascalCase multi-word；Hash 路由 |
| UI 组件库（Prime 系 7 包精确锁定） | `primevue` / `@primevue/themes` / `@primevue/forms` / `@primevue/auto-import-resolver` / `primeflex` / `primeicons` / `primelocale` | `4.5.5` / `4.5.4` / `4.5.5` / `4.5.5` / `4.0.0` / `7.0.0` / `2.6.0`（无 `^`，精确锁定） | `4.5.5` / `4.5.4` / `4.5.5` / `4.5.5` / `4.0.0` / `7.0.0` / `2.6.0` | **MIT 终版已锁定，禁止升级 5.x，禁止引入 Element Plus / Tailwind CSS 等第二框架**；PrimeFlex `.grid` 为 Flexbox |
| 图标体系 | `@fortawesome/fontawesome-free`（主力）+ `primeicons`（PrimeVue 内建） | `^7.3.1` / `7.0.0` | `7.3.1` / `7.0.0` | 组件脚本内统一从 `GameFrameX.Admin.Unified.Vue/src/utils/icons.ts` 导入具名图标 |
| 可视化与富编辑 | `echarts` / `chart.js` / `quill` / `@wangeditor/editor` / `monaco-editor` | `^6.1.0` / `^4.5.1` / `^2.0.3` / `^5.1.23` / `^0.44.0` | `6.1.0` / `4.5.1` / `2.0.3` / `5.1.23` / `0.44.0` | 图表色统一取自 `GameFrameX.Admin.Unified.Vue/src/theme/colors.ts`；复杂编辑控件窄屏挂载 `<NarrowScreenHint />` |
| 国际化与主题 | `vue-i18n` + 品牌蓝 11 阶色板（`50–950`，`500 = #03538f`）+ `.dark` class | `^11.4.16` | `11.4.16` | 5 语种（`zh-cn`/`en`/`zh-tw`/`ja`/`ko`）全同步，严禁新增硬编码中文 |

#### 样式、主题与交互的 4 级分层与本地扩展说明
- **主题/样式 4 级覆盖层级（对应源码真实落点）**：
  - **1 级（上游基座）**：`@primevue/themes/aura` + `primeflex/primeflex.css` + `primeicons/primeicons.css`；
  - **2 级（品牌预设层）**：`GameFrameX.Admin.Unified.Vue/src/main.ts` 的 `definePreset(Aura, { semantic: { primary: brandPrimaryPalette } })` 与 `darkModeSelector: '.dark'`；
  - **3 级（项目全局本地扩展层）**：`GameFrameX.Admin.Unified.Vue/src/theme/`（`brand.ts` 11 阶色板、`colors.ts` Canvas 图表色、`breakpoints.scss` 3 档断点、`z-index.scss` 6 档刻度、`primevue-overrides.scss` 全局排版/`.font-mono`/`.tabular-nums`/`.grid-cols-2|4`/`.p-toast` 窄屏限宽/`prefers-reduced-motion`、`common/transition.scss`、`mixins/index.scss`）；
  - **4 级（壳层、共享组件与特化页本地扩展层）**：`GameFrameX.Admin.Unified.Vue/src/layout/splitter/`（制图纸工作台 `--desk-paper`/`--desk-grid`）、`GameFrameX.Admin.Unified.Vue/src/components/*`（`CrudDataTable`/`BaseEditDialog`/`FieldGroup`/`FieldHelp`/`AppConfirmDialog`/`ServerSelector`）及登录门面特化层 `GameFrameX.Admin.Unified.Vue/src/views/public/login/`。
- **反馈与确认的本地扩展**：Ant Design 原始规范定义「提示 / 过程 / 结果」**3 级**反馈模型；本项目针对游戏运营高危操作（封禁/停服/发奖/合服），在 §7.2 本地扩展为 **L1–L4 四级反馈体系**，并在 §11.3 配套 **L1–L4 四级危险操作确认矩阵**。

### 3) 原始参考资料核对与原创转化边界

本规范核查以下 5 类原始公开规范（另附 W3C WCAG 2.1 对比度标准）并提炼转化为面向 GameFrameX Admin 游戏运营场景的原创规则；外部资料仅作为方法论输入，**不引入其外部组件库、字体资产或违背 PrimeVue Aura 的视觉套壳**：

| 参考类别 | 实查原始出处 URL | 吸收要点与在本文件中的落地章节 | 本项目维护边界 |
|---|---|---|---|
| Google `DESIGN.md` 格式规范 | [Google Labs 开源公告](https://blog.google/innovation-and-ai/models-and-research/google-labs/stitch-design-md/)、[google-labs-code/design.md](https://github.com/google-labs-code/design.md)、[docs/spec.md](https://github.com/google-labs-code/design.md/blob/main/docs/spec.md)、[Stitch Format Docs](https://stitch.withgoogle.com/docs/design-md/format) | YAML 令牌 + Markdown 设计理由双层结构、显式 Do/Don't、WCAG 对比度可检验（参照 [WCAG 2.1 SC 1.4.3](https://www.w3.org/WAI/WCAG21/Understanding/contrast-minimum.html)）；落地于头部 YAML Frontmatter、§2、§3、§13–§16 | 不强行引入 `@google/design.md` CLI 依赖；章节按 Admin 16 项业务诉求扩展 |
| `VoltAgent/awesome-design-md` | [VoltAgent/awesome-design-md](https://github.com/VoltAgent/awesome-design-md)、[vercel/DESIGN.md](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/vercel/DESIGN.md)、[linear.app/DESIGN.md](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/linear.app/DESIGN.md) | `AGENTS.md`（构建与工程流程）与 `DESIGN.md`（视觉与交互语言）双文件分工、可执行命名规则与具体组件参数；落地于元信息、§15、§16 | 仅采用文档组织范式，视觉值 100% 源自本仓源码，不套用外站色板 |
| Linear / Vercel 设计系统 | [Linear UI Redesign (Part II)](https://linear.app/now/how-we-redesigned-the-linear-ui)、[Linear: A calmer interface](https://linear.app/now/behind-the-latest-design-refresh)、[Vercel Geist Colors](https://vercel.com/geist/colors)、[Vercel Geist Typography](https://vercel.com/geist/typography) | 导航降噪让位于主内容区、发丝线单层结构（"Structure should be felt not seen" / "Draw each border once"）、半透明阴影、克制主色占比、亮暗表面层级与 Label/Copy/Tabular 字阶分离；落地于 §1–§5、§13 | 保留 GameFrameX 11 阶品牌蓝（`500 = #03538F`）与制图纸工作台纸面语义，不改用纯黑白或紫蓝风格 |
| IBM Carbon Data Table | [carbon-website data-table/usage.mdx](https://github.com/carbon-design-system/carbon-website/blob/main/src/pages/components/data-table/usage.mdx)、[data-table/style.mdx](https://github.com/carbon-design-system/carbon-website/blob/main/src/pages/components/data-table/style.mdx) | 表格 5 部件解剖、表头与行高协调、行悬停扫读、三态排序提示、上下文批量操作栏（显已选数 + 退出取消 + 批量态防误触单行）、行内操作 ≤3 平铺否则收敛、长加载优先骨架屏/局部提示；落地于 §8 与示例 B/C | 严格对齐本仓 `CrudDataTable` 锁死的 10 字段 `CrudColumnConfig` 契约，不引入 Carbon 组件 |
| Ant Design 中后台规范 | [Feedback](https://ant.design/docs/spec/feedback)、[Stay on the Page](https://ant.design/docs/spec/stay)、[Form Page](https://ant.design/docs/spec/research-form)、[Data Entry](https://ant.design/docs/spec/data-entry)、[Data Format](https://ant.design/docs/spec/data-format)、[Empty Status](https://ant.design/docs/spec/research-empty) | 原规范「提示 / 过程 / 结果」**3 级**反馈模型（**本项目在 §7.2 本地扩展为 L1–L4 四级反馈、§11.3 本地扩展为四级危险确认矩阵**）、同页闭环、表单分组阈值（`<7` / `7–15` / `>15`）与 Dialog/Drawer 分工、数字列右对齐与脱敏分级、空态原因+行动邀请；落地于 §7–§11 与示例 A–D | 按 PrimeVue 组件能力与本仓 `showConfirm`/`BaseEditDialog`/`FieldGroup` 落地，不引入 Ant Design |

---

## 1. 设计定位

### 1.1 产品与受众
- **产品形态**：GameFrameX Admin 是面向独立游戏开发者、小团队运营、GM 与客服的**游戏运营与联运控制台**（后端 `.NET 10 + SqlSugar` 三宿主 + 前端 `Vue 3 + PrimeVue` 单壳），不是通用 OA / CRM 或营销展示站。
- **信息架构与权限/筛选边界**：
  - 单壳 9 根运营中心：总览（`dashboard`）、区服（`serverCenter`）、内容运营（`noticeCenter`）、在线运维（`gmCenter`）、玩家（`playerCenter`）、商业化（`commerceCenter`）、C 端交付（`clientDelivery`）、审计（`audit`）、系统（`system`）。
  - `全局配置` 仅 SuperAdmin 可见，普通管理员业务功能严禁落入全局配置。
  - **前端筛选 vs 后端授权边界（强约束）**：
    - 当前单游戏前端顶栏 `ServerSelector`（`GameFrameX.Admin.Unified.Vue/src/components/server-selector/ServerSelector.vue` + `GameFrameX.Admin.Unified.Vue/src/stores/server.ts`）**仅代表前端查询与视图筛选范围**，绝不构成后台数据授权边界；
    - 真实访问控制与数据隔离一律由后端权威校验：单游戏态下走菜单按钮权限与端点鉴权，多应用授权隔离态下（见 `gfx-doc/decisions/2026-12-12-application-access-isolation.md` 与 `GameFrameX.Admin.Unified.Api/GameFrameX.Core/Service/Application/ApplicationAuthorizationService.cs`）由请求头 `X-Application-Id` 声明目标应用、后端直查应用成员关系与角色动作权限校验，未授权应用或越范围请求由服务端直接拒绝。

### 1.2 核心视觉气质
- **「纸面工作台」克制美学**：外壳（`GameFrameX.Admin.Unified.Vue/src/layout/splitter/SplitterLayout.vue`、`GameFrameX.Admin.Unified.Vue/src/layout/splitter/component/SplitterMain.vue`）以制图纸色纸与 24px/120px 淡蓝格网为工作台底面，业务页面以高对比纸面卡片（`--p-content-background` + 1px 发丝线）浮于其上。
- **效率与可信优先**：
  - 导航、顶栏、分割线主动降噪，把视觉焦点留给数据表、状态异常与高风险确认信息；
  - 品牌蓝 `#03538F`（色阶 `500`）只承担主动作（Primary CTA）、当前焦点与主数据系列，不铺大面积高饱和彩底；
  - 动效极度克制，仅用于状态切换确认（如侧栏 250ms 折叠、按钮按压），拒绝纯装饰动画。
- **门面与后台的视觉边界**：登录页（`GameFrameX.Admin.Unified.Vue/src/views/public/login/`）的三张 schematic 图纸插画、四角注册标记、滑块盖章压印属于 `GameFrameX.Admin.Unified.Vue/DESIGN.md` 定义的门面叙事装置；后台业务页只复用同一套 `--p-*` 令牌、发丝线、等宽数据与对比度纪律，不把图纸插画与盖章动画铺进普通业务页。

---

## 2. 品牌色彩

### 2.1 品牌主色 11 阶色板（`50–950`，`500` 为 `#03538F`；唯一真源：`GameFrameX.Admin.Unified.Vue/src/theme/brand.ts`）

品牌主色取自项目 Logo（`GameFrameX.Admin.Unified.Vue/src/assets/logo-mini.svg`）深海蓝 `#03538F`，经 `@primeuix/themes` `palette('#03538F')` 固化为 **`50` 至 `950` 共 11 阶**字面量（源码 `brand.ts` 使用小写十六进制，如 `'#03538f'`，与 `#03538F` 大小写等价），并在 `GameFrameX.Admin.Unified.Vue/src/main.ts` 通过 `definePreset(Aura, { semantic: { primary: brandPrimaryPalette } })` 注入 `GameFrameXPreset`：

| 色阶 | 源码字面量（`brand.ts`） | PrimeVue 变量 | 典型用途 |
|---|---|---|---|
| `50` | `#f2f6f9` | `--p-primary-50` | 极淡选中底、浅色态提示底（**暗色下勿直接与 `surface-50` 混作背景**） |
| `100` | `#c3d6e4` | `--p-primary-100` | 文本选中态、柔和强调填充 |
| `200` | `#93b5cf` | `--p-primary-200` | 工作台格网线（38% 细格 / 62% 主格）、柔和描边 |
| `300` | `#6394ba` | `--p-primary-300` | 次级线稿、聚焦辅助描边 |
| `400` | `#3374a4` | `--p-primary-400` | 暗色模式自动提亮主色、工作台底纸混色基准 |
| `500` | `#03538f`（即 `#03538F`） | `--p-primary-500` / `--p-primary-color`（亮色） | **品牌主色**：主按钮、活跃导航、主折线系列、聚焦边框 |
| `600` | `#03477a` | `--p-primary-600` | 主按钮 Hover |
| `700` | `#023a64` | `--p-primary-700` | 主按钮 Active 按压 |
| `800` | `#022e4f` | `--p-primary-800` | 深墨强调 |
| `900` | `#012139` | `--p-primary-900` | 极深墨 |
| `950` | `#011524` | `--p-primary-950` | 暗部最深阶 |

- **旧源码注释说明**：`GameFrameX.Admin.Unified.Vue/src/theme/brand.ts` 第 5 行注释、`GameFrameX.Admin.Unified.Vue/src/main.ts` 第 32 行注释（以及本次范围外的历史文档 `GameFrameX.Admin.Unified.Vue/PRODUCT.md` 第 23 行与第 30 行两处，不在本次 6 文件修改范围内、保持原样）仍存在「10 阶 / 十阶」历史表述差异，实际导出对象共 **11 个色阶键（`50–950`，其中 `500 = #03538f` / `#03538F`）**；文档与自动化验收统一以源码实际导出的 11 阶为准（本次仅文档说明，不改主题源码）。
- **单点修改原则**：后续如需调整品牌主色，只能修改 `GameFrameX.Admin.Unified.Vue/src/theme/brand.ts` 一处，严禁在页面或组件中写死 `#03538f` 等品牌 hex。

### 2.2 中性表面与文本令牌（只认 PrimeVue 4 `--p-*`）

| 语义角色 | 权威 CSS 变量 | 使用规则 |
|---|---|---|
| 卡片/侧栏/顶栏纸面底 | `var(--p-content-background)` | 亮色 `#ffffff` / 暗色 `#18181b`，替代所有硬编码 `#fff` 与旧 `surface-card` |
| 发丝线边框/分割线 | `var(--p-content-border-color)` | 所有卡片、表格、顶栏、侧栏结构线统一使用 |
| 悬浮底色 | `var(--p-content-hover-background)` | 列表行、工具图标、下拉项悬停态 |
| 主文字/标题 | `var(--p-text-color)` | 正文、表头、Dialog Header（**禁止内联写死 `#fff`/`#000`**） |
| 次要文字/标签/辅助说明 | `var(--p-text-muted-color)` | 表单标签、空态、辅助说明 `FormHelpText`、时间戳副信息 |
| 工作台色纸底 | `color-mix(in srgb, var(--p-content-background) 90%, var(--p-primary-400))` | 定义于 `GameFrameX.Admin.Unified.Vue/src/layout/splitter/SplitterLayout.vue` `--desk-paper`，亮暗自动换墨 |

> **关键避坑**：PrimeVue 4 Aura preset **不存在** `--p-surface-ground`；严禁引用 Element Plus 或 PrimeVue 3 遗留变量（`--text-color-secondary`、`--surface-ground`、`--primary-color`、`--text-color`、`--red-500`）以及旧实用类（`surface-100`、`surface-card`、`surface-ground`、`text-color-secondary`）。

### 2.3 功能语义色、PrimeVue 4.5.5 真实 `severity` 与本地消息封装 API

- **PrimeVue 4.5.5 组件真实 `severity` 联合类型（严禁混写 `Message` 的 `error` 与 `Button`/`Tag` 的 `danger`）**：
  - **`Button`**（`Button.d.ts`）：`'secondary' | 'success' | 'info' | 'warn' | 'help' | 'danger' | 'contrast'`（默认主色按钮省略 `severity`；危险按钮用 **`danger`**）；
  - **`Tag`**（`Tag.d.ts`）：`'secondary' | 'success' | 'info' | 'warn' | 'danger' | 'contrast'`（危险标签用 **`danger`**）；
  - **`Message`**（`Message.d.ts` L109）：`'success' | 'info' | 'warn' | 'error' | 'secondary' | 'contrast'`（错误/高危告警消息用 **`error`**，**不存在 `danger`**）。
- **警示态强约束**：PrimeVue 组件一律写 **`warn`**，严禁写 **`warning`**（`pnpm run check:frontend` 的 `primevue-severity` 会直接拦截）。
- **本地抽象 `GameFrameX.Admin.Unified.Vue/src/utils/message.ts` 真实 API 签名**：
  - `MessageType = 'success' | 'error' | 'warning' | 'info'`，内部 `severityMap` 仅在此处将 `'warning'` 映射为 PrimeVue Toast 的 `'warn'`；
  - 导出函数：`showMessage(message: string, type: MessageType = 'info')`、`showSuccess(message: string)`、`showError(message: string, sticky: boolean = false)`、`showWarning(message: string)`；
  - `ConfirmOptions`（L59–70）真实字段为 `{ confirmText?: string; cancelText?: string; type?: 'default' | 'danger'; onAccept?: () => Promise<unknown> }`——**仅支持 `'default'` 与 `'danger'`，不存在 `type: 'warning'`**。
- 运营状态语义统一映射：

| 业务语义 | `Button` / `Tag` `severity` | `Message` `severity` | 典型游戏运营状态 |
|---|---|---|---|
| 正常 / 成功 / 在线 / 生效 | `success` | `success` | 区服在线、订单已发货、邮件已发布、申诉通过、账号正常 |
| 提示 / 信息 / 进行中 / 草稿 | `info` | `info` | 草稿、排队中、审批中、只读说明、普通道具标签 |
| 警示 / 待处理 / 维护 / 沙箱 / 撤回 | `warn` | `warn` | 区服维护、待审举报、沙箱测试订单、已撤回活动、即将过期凭证 |
| 危险 / 失败 / 封禁 / 异常 / 阻断 | `danger` | `error` | 账号封禁、发货失败、停服/宕机、不可逆删除与强确认警告 |
| 归档 / 停用 / 历史 / 中性 | `secondary` | `secondary` | 已合服/已归档、禁用开关、无数据占位 |

- **Canvas 图表色隔离**：ECharts 等 Canvas 场景无法读取 CSS 变量，统一从 `GameFrameX.Admin.Unified.Vue/src/theme/colors.ts` 导入（`BRAND_BLUE`、`CHART_SERIES_COLORS`、`CHART_AXIS_COLORS`、`DECORATIVE_GRADIENTS`、`CATEGORY_ICON_COLORS`）；样式层（`.scss` / `<style>`）禁止反向依赖 `colors.ts`。

---

## 3. 字体排版

### 3.1 字体栈（真源：`GameFrameX.Admin.Unified.Vue/src/theme/primevue-overrides.scss`）
- **正文字体栈**：`-apple-system, BlinkMacSystemFont, 'Segoe UI', 'PingFang SC', 'Hiragino Sans GB', 'Microsoft YaHei', sans-serif`（`body` 默认 `14px`、`line-height: 1.5`）。不额外引入第三方 Web Font，避免加载闪烁与离线部署依赖。
- **等宽字体公共类 `.font-mono`**：`ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, "Liberation Mono", "Courier New", monospace !important`。
  - **必用场景**：AccessKey/Secret、JSON 配置/策略载荷、SQL/Diff 内容、动态作业 C# 脚本、含字母/连字符的第三方订单号/PlanId/交易哈希、Webhook 回调 URL、雪花长 ID 详情展示。
  - **禁止事项**：禁止在页面 scoped CSS 内重复手写等宽字体栈；向 `TextareaField` 等封装组件透传等宽样式时，必须直接使用全局 `.font-mono`（或在父层 `:deep()`），避免 scoped `data-v` 匹配不到内部 `textarea` 导致静默失效。

### 3.2 字号与字重阶梯

| 层级 | 字号 / 行高 | 字重 | 典型场景 |
|---|---|---|---|
| KPI 主读数 | `24px–32px` / `1.2` | `700–800` | 首页核心指标卡、订单汇总主数字（必配 `.tabular-nums`） |
| 页面主标题 | `20px–22px` / `1.25` | `700–800` | 仪表盘标题、独立向导页 `<h1>`/`<h2>` |
| 卡片/分组标题 | `16px` / `1.4` | `600` | `Card` header、`Dialog` header、`ServerHealthCard h2` |
| 正文基准 | `14px` / `1.5` | `400`（标签/表头 `500–600`） | 表格内容、表单输入、按钮文字、普通说明 |
| 辅助与元信息（最小下限） | `12px` / `1.4` | `400` | `FormHelpText` 字段说明、时间戳副标、表注、分页汇总 |

- **最小字号硬线**：后台业务界面最小字号为 **`12px`**（废止 10px/11px，仅登录门面子契约的图纸角标与版头编号豁免）。
- **淘汰 13px 双轨**：新增与改造代码辅助说明统一用 `12px`、正文统一用 `14px`，不再混用 `13px`。

### 3.3 数字排版与对比度纪律
- **等宽数字（Tabular Figures）**：所有表格数字列、时间戳、金额、百分比、进度计数、KPI 读数必须启用 `font-variant-numeric: tabular-nums`（全局工具类 `.tabular-nums`，`CrudDataTable` 声明 `numeric: true` 时自动向数据单元格 `td` 添加 `bodyClass="tabular-nums"`），避免纵向扫读或动态刷新时数字左右跳动。
- **弱化不降透明度**：次要说明必须使用完整 `var(--p-text-muted-color)` 配 `12px` 字号，禁止对文字叠加 `opacity` 或透明 `color-mix` 压低对比度。

---

## 4. 间距布局

### 4.1 全局外壳尺寸与结构（真源：`GameFrameX.Admin.Unified.Vue/src/layout/splitter/`）
- **左侧导航栏（`GameFrameX.Admin.Unified.Vue/src/layout/splitter/SplitterLayout.vue` / `GameFrameX.Admin.Unified.Vue/src/layout/splitter/component/SplitterAside.vue`）**：桌面展开宽 `220px`，折叠宽 `64px`（与 `GameFrameX.Admin.Unified.Vue/src/layout/navigationMenu/VerticalMenu.vue` `.menu-collapsed` 强绑定，修改必须同步）；右侧 `1px solid var(--p-content-border-color)` 发丝线。`<1024px` 视口切换为左侧 `GameFrameX.Admin.Unified.Vue/src/layout/splitter/component/MobileMenuDrawer.vue`（宽 `260px`），不占主区宽度。
- **顶栏（`GameFrameX.Admin.Unified.Vue/src/layout/splitter/component/SplitterHeader.vue` + `GameFrameX.Admin.Unified.Vue/src/layout/navigationBars/topBar/index.vue`）**：固定高 `50px`，左右内距 `16px`，底部 1px 发丝线；左侧为 `44×44px` 折叠按钮 + 面包屑；右侧为全局 `ServerSelector`（非超管显示，桌面 Select 宽 `180px` / 手机 `130px`）+ `GameFrameX.Admin.Unified.Vue/src/layout/navigationBars/topBar/UserDropdown.vue`。
- **标签栏与主滚动区（`GameFrameX.Admin.Unified.Vue/src/layout/splitter/component/SplitterMain.vue`）**：顶部 `TagsView` 标签栏（`z-index: $z-index-sticky`），中间 `.desk-scroll` 工作台滚动容器内距 `16px`，底部 `Footer`。

### 4.2 间距阶梯（4px 基准）
- `4px`：字段与 `FormHelpText` 上距、图标与按钮文字间距（`mr-1`）、工具栏小图标按钮间距。
- `8px`：同一页面内搜索 `Card` 与列表 `Card` 间距、按钮组间距（`gap: 8px`）、搜索表单标签与控件间距。
- `12px`：`BaseEditDialog` 表单行垂直间距（`fieldGap: '12px 16px'`）、分页器与表格间距（`margin-top: 12px`）。
- `16px`：页面滚区边缘内距、卡片主内距、仪表盘模块列间距、表单列间距。
- `24px`：独立向导/配置页大语义分区间距。

### 4.3 栅格与工具类硬规则
1. **PrimeFlex `.grid` ≠ CSS Grid**：PrimeFlex `4.0.0` 的 `.grid` 是 `display: flex; flex-wrap: wrap`。当需要使用 `grid-template-columns`（包括 `primevue-overrides.scss` 提供的响应式 `.grid-cols-2` / `.grid-cols-4`）时，容器**必须显式声明 `display: grid`**，禁止写成 `<div class="grid grid-cols-4">` 导致栅格失效。
2. **严禁 Tailwind 假类名**：本项目未安装 Tailwind CSS；布局与对齐一律使用 PrimeFlex 4 真实类名（`flex`、`flex-column`、`align-items-center`、`justify-content-between`、`gap-2`、`w-full`），严禁 `flex-col`、`items-center`、`justify-between`、`space-y-*` 等无效类名。
3. **单页信息密度与防嵌套**：业务页优先呈现「顶部筛选 + 主数据表」单屏可读结构，卡片嵌套不超过 2 层；主表格横向宽度优先让给核心业务列，不用多余侧栏或无效装饰留白挤压数据表。

---

## 5. 圆角边框阴影

### 5.1 圆角规范
- **通用后台**：卡片与内容面板统一继承 `var(--p-content-border-radius)`；表单输入、按钮、Tag 遵循 PrimeVue Aura 默认圆角体系，不局部覆盖成大圆角胶囊卡片（除圆形头像/图标按钮 `50%` 外）。
- **登录门面特化**：沿用 `GameFrameX.Admin.Unified.Vue/DESIGN.md` 定义的 `4px`（图纸/盖章）/ `6px`（控件内件）/ `8px`（标准按钮/滑轨）/ `14px`（操作员卡）。

### 5.2 边框与分割线纪律
- **单线原则**：容器描边统一 `1px solid var(--p-content-border-color)`；相邻区域共享一条边线，避免卡片内再套带全框边框的子容器产生双线视觉噪音。
- **装饰线无交互暗示**：非可拖拽分割线（如 `.layout-divider`）禁止出现 `col-resize` 光标或 hover 变色。
- **分组分隔**：表单弹窗内优先使用 `GameFrameX.Admin.Unified.Vue/src/components/base-edit-dialog/FieldGroup.vue`（`Divider` 或 `Fieldset`），保持与 `BaseEditDialog` CSS 变量 `--bed-columns`/`--bed-gap` 一致。

### 5.3 阴影与 Z-Index 分层
- **阴影极简**：常态页面卡片、表格、工具栏使用「纸面背景 + 1px 发丝线」，**不添加常规投影**；阴影只留给明确脱离文档流的浮层（`Dialog`、`Drawer`、`Popover`、`Toast`、下拉面板），且必须保持柔和半透明单层，禁止硬 offset 投影、霓虹发光或用阴影抬升替代常规按钮 hover。
- **Z-Index 6 档刻度（真源：`GameFrameX.Admin.Unified.Vue/src/theme/z-index.scss`）**：

| 刻度变量 | 数值 | CSS 变量 | 适用层 |
|---|---|---|---|
| `$z-index-local` | `10` | — | 局部防遮挡（如顶栏折叠按钮） |
| `$z-index-raised` | `20` | — | 组件内局部提层（如验证刷新浮层） |
| `$z-index-block` | `40` | `--z-index-block` | 块级遮罩（`v-block-loading`） |
| `$z-index-overlay` | `100` | — | 自定义浮层预留 |
| `$z-index-sticky` | `1000` | — | 吸顶栏（`TagsView`，对齐 PrimeVue overlay 基准） |
| `$z-index-fullscreen` | `99999` | — | 全屏覆盖关闭入口（`CloseFull`） |

- 跨层叠放严禁手写裸数字 z-index；引用 `$z-index-*` 或 `@include bp-*` 的 `<style>` 块必须显式声明 `lang="scss"`（纯 CSS 块不会经 Vite `additionalData` 预处理，会静默丢弃规则）。

---

## 6. 图标

### 6.1 图标来源与引入方式
- **主力图标库**：FontAwesome Free `7.3.1`（`GameFrameX.Admin.Unified.Vue/src/utils/fontawesome.ts` 已全局注册 `fas`/`far`/`fab` 与 webfont）。
  - 在 `<script setup>` / 组件 props 传组件对象时，**统一从 `GameFrameX.Admin.Unified.Vue/src/utils/icons.ts` 导入具名图标**（如 `faUsers`、`faServer`、`faTrash`），禁止直接零散从 `@fortawesome/free-solid-svg-icons` 导入。
  - 在模板类名或 `CrudAction.icon` 配置字符串时，使用标准 `fa-solid fa-*` 类名。
- **PrimeIcons（`pi pi-*`）边界**：仅用于 PrimeVue 原生组件内部默认图标与 `AppConfirmDialog` / `showConfirm`（如 `pi-exclamation-triangle`、`pi-trash`），业务表格与工具栏按钮禁止混用 `pi-*` 与 `fa-*`。

### 6.2 游戏运营高频动作标准图标映射

严禁「动词与图标语义错配」（例如停服误用播放键、封禁/开服误用编辑笔）：

| 动作语义 | 标准图标类名 | `GameFrameX.Admin.Unified.Vue/src/utils/icons.ts` 符号 | 建议按钮风格 |
|---|---|---|---|
| 查询 / 搜索 | `fa-solid fa-magnifying-glass` | `faMagnifyingGlass` | Primary |
| 新增 / 创建 | `fa-solid fa-plus` | `faPlus` | Primary / Outlined |
| 编辑 / 修改 | `fa-solid fa-pen-to-square` | `faPenToSquare` | Link |
| 查看详情 | `fa-solid fa-eye` / `fa-circle-info` | `faEye` / `faCircleInfo` | Link |
| 删除 / 批量删除 | `fa-solid fa-trash` | `faTrash` | Text / Solid + `danger` |
| 刷新 / 重载 | `fa-solid fa-arrows-rotate` | `faArrowsRotate` | Text / Secondary |
| 重启区服 / 重试 | `fa-solid fa-rotate-right` | `faRotateRight` | Link / `warn` |
| 启动 / 开服 | `fa-solid fa-play` | `faPlay` | Link / `success` |
| 停服 / 暂停 | `fa-solid fa-power-off` / `fa-pause` | `faPowerOff` / `faPause` | Text / `danger` |
| 封禁 / 锁定 | `fa-solid fa-lock` | `faLock` | Text / `danger` |
| 解封 / 解锁 | `fa-solid fa-lock-open` | `faLockOpen` | Link / `warn` |
| 发布 / 推送 / 补发 | `fa-solid fa-paper-plane` | — | Primary / `warn`（高危需弹窗） |
| 撤回 / 回滚 | `fa-solid fa-rotate-left` | `faRotateLeft` | Link / `warn` 或 `danger` |
| 导出 / 下载 | `fa-solid fa-download` | `faDownload` | Text / Secondary |
| 列配置 / 设置 | `fa-solid fa-sliders` / `fa-gear` | `faGear` | Text / Secondary |

### 6.3 尺寸、降噪与可访问性
- 按钮与行内操作图标随正文 `14px`–`16px`；顶栏图标 `16px`–`20px`；空态主图标 `40px`（`var(--p-surface-400)`）。
- 不为普通分组标题或纯文本表格列强行配彩色装饰图标。
- 装饰图标加 `aria-hidden="true"`；纯图标按钮必须提供国际化 `:aria-label` 与 `:title`（或 `v-tooltip`）。

---

## 7. 基础组件

### 7.1 按钮层次与异步防连点（已实现 vs 新增要求）
- **主动作唯一性**：单个表单、弹窗底部或卡片操作栏最多保留 1 个实心 Primary 按钮；其余动作降级为 `outlined`、`secondary`、`text` 或 `link`。
- **弹窗底栏顺序**：右对齐，`取消`（`text` 或 `secondary`）在左，主确认/危险确认按钮在右。
- **异步防重真实能力划分**：
  - **已实现（基础层）**：
    - `BaseEditDialog`（`GameFrameX.Admin.Unified.Vue/src/components/base-edit-dialog/index.vue` L16）内置确认键 `:loading="submitting"`，配合 `GameFrameX.Admin.Unified.Vue/src/composables/useEditDialog.ts` L121–156 重入守卫；
    - L2 `showConfirm`（`GameFrameX.Admin.Unified.Vue/src/utils/message.ts` L59–114）已支持 `ConfirmOptions.onAccept?: () => Promise<unknown>`（点击确认后不关闭弹窗，将 `acceptProps.loading` 置 `true` 至 Promise 完结）与 `type: 'danger'`（挂载 `group: 'danger'` + `p-button-danger` 红色确认键）。
  - **新增要求（消费页与 L3 专用弹窗）**：
    - 所有业务页 L2 危险确认调用 `showConfirm` 时必须显式传入 `{ type: 'danger', onAccept }`；
    - L3 单次动作使用 `BaseActionDialog` 提供提交防重与关闭保护。业务组件提供影响范围、警示、确认条件和 `confirmSeverity`。独立多步流程自行提供等效保护。

### 7.2 反馈组件四级体系（基于 Ant Design 3 级模型的本地扩展；真源：`GameFrameX.Admin.Unified.Vue/src/utils/message.ts`、`GameFrameX.Admin.Unified.Vue/src/utils/http/shared.ts`）

| 级别 | 承载组件 / API | 时长与打断策略 | 适用场景 |
|---|---|---|---|
| L1 轻量瞬时结果 | `Toast`（`showSuccess` 3000ms / `showMessage` info 3500ms / `showWarning` 4500ms / `showError` 6000ms） | 非阻塞自动消失（右上角，窄屏 `max-width: calc(100vw - 40px)`） | 保存/删除成功、复制成功、常规校验失败、一般接口异常 |
| L2 重要/长文本失败 | `showError(msg, true)`（sticky 粘滞）或 `<Message severity="error">` / 结果弹窗 | 不自动消失，须手动关闭或停留在页内 | 批量操作失败汇总、需复制排查的错误详情、主数据加载失败 |
| L3 页内/弹窗常驻提醒 | PrimeVue `<Message severity="info\|warn\|error\|success" :closable="false">`（注意错误/高危态用 `error`，无 `danger`） | 静态嵌入内容流，亮暗自动适配 | 不可逆操作前警告、权限范围说明、合服 Dry-Run 影响摘要 |
| L4 阻塞式确认 | L2 `showConfirm(msg, title, { type: 'danger', onAccept })` 或 L3 动作确认 `BaseActionDialog` | 模态阻断，显式确认/取消 | 单行删除、封禁/停服、邮件发布/撤回、批量危险操作 |

- **拦截器去重原则**：HTTP 业务失败（`code !== 0`）与 HTTP ≥ 400 错误已由 `GameFrameX.Admin.Unified.Vue/src/utils/http/shared.ts` 统一查 `errors.codes.<code>` 本地化并弹出 Toast，业务调用方禁止再重复 `showError`。

### 7.3 表单输入与辅助控件
- **Select 搜索必开**：非极简二元下拉的生产 `<Select>` 一律带 `filter` prop（**禁止写无效的 `filterable`**）；编辑态禁用 `<Select>` 必须在历史值缺失于当前候选项时注入兜底 option，禁止显示 placeholder 空白。
- **密码输入**：统一使用 `<Password :feedback="false" toggleMask class="w-full">`，禁止裸 `<InputText type="password">`。
- **字段说明与 `FieldHelp` 真实无障碍绑定**：
  - 优先使用 `FieldHelp`（`GameFrameX.Admin.Unified.Vue/src/components/form-help-text/FieldHelp.vue`）或轻量内联 `FormHelpText`（`GameFrameX.Admin.Unified.Vue/src/components/form-help-text/index.vue`）。
  - **已实现**：`FieldHelp.vue` L5 与 L19 渲染 `<slot :descriptionId="expanded ? helpId : undefined"/>` 与 `<FormHelpText v-show="expanded" :id="helpId">`，展开按钮已绑定 `:aria-expanded="expanded"` 与 `:aria-controls="helpId"`。
  - **新增要求与真实用法**：`FieldHelp` 不会自动改写子控件 DOM 属性，消费端（以及改造后的字段壳组件）**必须通过作用域插槽解构 `descriptionId` 并显式绑定到表单输入控件的 `:aria-describedby="descriptionId"`**（注：当前存量 `GameFrameX.Admin.Unified.Vue/src/components/crud-form-fields/TextField.vue` 与 `SelectField.vue` 尚未消费 `descriptionId` 透传，属待渐进补齐的存量缺口）。
  - 验收检查点：点击帮助按钮展开说明后，断言输入控件 `aria-describedby` 非空且等于对应可见 `.form-help-text` 元素的 `id`；收起后 `aria-describedby` 移除。
- **单选 / 多选 / 开关选型**：≤4 个互斥固定选项优先 `RadioButton`/`SelectButton`，≥5 项或动态数据走 `Select filter`；表单内随提交生效的布尔配置使用 `ToggleSwitch`（新增态 `IsEnabled` 默认 `false`），列表中即时生效开关必须配防抖或确认提示。

### 7.4 自定义控件交互反馈与触控目标
- 自定义可点击元素（顶栏工具按钮、TagsView 标签、通知条目等）必须实现 `:active` 双通道反馈：背景加深 + `transform: scale(0.92~0.96)`（保证 `prefers-reduced-motion` 关闭缩放后仍有清晰视觉响应）。
- 小图标按钮最小可点热区 `36×36px`（如 `CrudDataTable` `bp-down(sm)` 行内操作按钮、TagsView 关闭/刷新按钮），顶栏折叠按钮 `44×44px`。

---

## 8. 表格数据

### 8.1 标准数据表契约与默认值划分（真源：`GameFrameX.Admin.Unified.Vue/src/components/crud-data-table/`）
- 普通列表页统一采用 `CrudDataTable`（`GameFrameX.Admin.Unified.Vue/src/components/crud-data-table/index.vue`）+ `useCrudTable`（`GameFrameX.Admin.Unified.Vue/src/composables/useCrudTable.ts`）+ 声明式 `:columns="CrudColumnConfig[]"`（树形列表如 `GameFrameX.Admin.Unified.Vue/src/views/platform/system/menu/index.vue` 必须使用 PrimeVue `TreeTable`）。
- `CrudColumnConfig`（`GameFrameX.Admin.Unified.Vue/src/components/crud-data-table/types.ts` L40–78）锁定 **10 项字段集**：`field`、`header`、`width?`、`align?`、`numeric?`、`frozen?`、`sortable?`、`sensitive?`、`bodyKey?`、`responsivePriority?`（与 `gfx-doc/dev/frontend-admin/spec.md` 一致，不可私自扩字段）。
- **组件默认值 vs 页面级规范要求（清晰区分）**：
  - **组件默认已内置**（`crud-data-table/index.vue` L44）：内部 `<DataTable>` 仅默认开启 `scrollable`、`resizableColumns`、`columnResizeMode="expand"`；
  - **页面级显式透传要求**：PrimeVue `DataTable` 的 **`showGridlines` 与 `stripedRows` 默认值均为 `false`**，并非 `CrudDataTable` 内置默认；新建与改造 CRUD 列表页须在 `<CrudDataTable>` 上显式透传 `showGridlines stripedRows`（经 `v-bind="$attrs"` 生效），保持表头与数据行密度统一、行悬停清晰，避免嵌套表格。

### 8.2 列宽、数字与 ID 对齐统一口径及溢出（与 `spec.md` 完全一致）
- **统一对齐规则**：
  1. **文本 / 名称 / 账号 / 描述 / 原因**：左对齐（表头 `th` 与单元格 `td` 均为 `left`）。
  2. **可比较数值列（金额、价格、数量、计数、人数、百分比、权重、排序号）与声明式 `:columns` 渲染的纯数字业务 ID 列（`roleId`、`accountId`、`areaId`、`gameShopId`、`templateId`、`serverCampaignId` 等）**：**必填 `numeric: true`**——`CrudDataTable`（L63–68）自动给表头 `th` 与单元格 `td` 施加默认右对齐（`textAlign: 'right'`），并仅向数据单元格 `td` 添加 `bodyClass="tabular-nums"`（`font-variant-numeric: tabular-nums`）。
  3. **`CrudDataTable` 内置主键首列（`showIdColumn`，L45–52）**：组件固定 `:headerStyle/:bodyStyle="{ textAlign: 'center' }"`（居中）；后续演进或自定义 `#body-id` 时补充 `.tabular-nums` / `.font-mono`。
  4. **含字母/连字符的混合标识符（第三方订单号、PlanId、AccessKey、交易哈希等）**：必须使用 `.font-mono`（等宽字体）并保持完整字符串透传（严禁 `Number()` 截断雪花长 ID，严禁千分位逗号）；纯字符串混合编号可显式指定 `align: 'left'`，与表头一致。
  5. **绝对时间列（`createdTime`、`publishedTime` 等）**：左对齐（表头 `th` 与单元格 `td` 一致），通过 `formatUnix()` 输出 24 小时制 `YYYY-MM-DD HH:MM:SS` 并挂 `.tabular-nums`。
  6. **状态 `Tag` / 布尔标识**：左对齐或居中（同表统一）。
- **PrimeVue 4.5 对齐实现约束**：PrimeVue `Column` 不存在 `align`/`alignHeader` prop，声明式 `CrudColumnConfig` 已自动映射至 `:headerStyle/:bodyStyle="{ textAlign }"`；手写 `DataTable` 时必须同样用 `headerStyle`/`bodyStyle` + `bodyClass="tabular-nums"`。
- **长文本溢出**：描述、JSON、失败原因等长字段须设合理列宽并控制换行或省略（配详情弹窗/Tooltip 查看全文），禁止把整表横向撑爆。

### 8.3 工具栏、排序、批量操作栏与行内操作
- **表头工具栏**：右侧默认提供列显隐与顺序配置 `GameFrameX.Admin.Unified.Vue/src/components/crud-data-table/ColumnConfigPanel.vue`（偏好键 `crud-table:columns:${authPrefix}`）和按需导出的 Excel 按钮（`exportRequest` 传入生成的导出方法 + `${authPrefix}:export`，自动排除 `sensitive: true` 列）；左侧 `#toolbar-left` 承载业务上下文动作或批量操作条。
- **排序**：可排序列显式标 `sortable: true`，三态清晰（未排序 / 升序 / 降序），分页请求体同步透传排序字段与方向。
- **上下文批量操作栏（新增规范）**：
  - 支持多选的表格（`#extra-columns` 放 `selectionMode="multiple"`），复选框列显隐必须经 `auth('<entity>:<batchAction>')` 配合 `v-if` 控制挂载，批量按钮同时受 `v-auth` 或 `v-if` 权限门禁保护；
  - 选中 ≥1 行时，在表格顶部工具栏区域显现清晰的上下文批量栏：展示**已选条数**、受权限控制的批量操作按钮（危险类标 `severity="danger"`）与**清空选择**按钮；
  - 翻页、重新查询、重置筛选、批量提交完成或失败刷新后，**必须清空已选数组**并复位表头全选框，防止跨页残留旧选中项；
  - 批量选择激活时，建议弱化或禁用单行破坏性按钮，避免运营人员混淆「当前行」与「已选 N 行」。
- **行内操作列**：固定右侧（`frozen alignFrozen="right"`），受 `hasAnyAuth(...)` 控制整体显隐；常规操作 ≤3 项直接平铺（详情/编辑/删除），操作数超过 3 项时优先将低频动作收纳到详情/处置抽屉或溢出菜单，防止操作列宽度失控（参考 `actionColumnWidth` 尽量控制在 `140px–260px`）。

### 8.4 加载态、空态、敏感列与分页
- 加载态：表格使用 `v-block-loading="loading"` 局部遮罩（不锁死顶栏/导航），禁止列表空白闪烁。
- 空态：必须区分「无数据」与「按筛选条件无结果（提示清除筛选）」，以及「接口异常（提示重试）」（见下方示例 C）。
- 敏感列：手机号、余额、密钥、Token 等必须标记 `sensitive: true`，保证既不在列配置面板可被误暴露、也不会随 Excel 导出泄露。
- 分页：置于表格正下方居中，`totalRecords` 驱动总页数，`pageCount <= 1` 自动隐藏分页器；`rowsPerPageOptions` 不超过 `MAX_PAGE_SIZE`。

---

## 9. 表单弹窗

### 9.1 载体选型与默认值：Dialog vs Drawer vs 独立页

| 载体 | 适用场景 | 宽度、默认值与交互契约 | 仓库典型示例（完整相对路径） |
|---|---|---|---|
| `BaseEditDialog`（模态 `Dialog`） | 标准 CRUD 新增/编辑（≤15 字段或分组可控） | 默认宽 `min(720px, calc(100vw - 32px))`；**默认 `scrollable: false`**（长表单须显式传 `scrollable`，按 `scrollMaxHeight: '65vh'` 限高滚动）、`draggable: true`；内置 `useEditDialog` + `:loading="submitting"` 防重 + `useRequiredFields`；**`views` 禁止直接调 `useEditDialog`** | `GameFrameX.Admin.Unified.Vue/src/views/application/playerCenter/gameUserEntity/component/EditDialog.vue`、`GameFrameX.Admin.Unified.Vue/src/views/application/serverCenter/gameAreaEntity/component/EditDialog.vue` |
| `BaseActionDialog` | 发布、撤回、重试、审核、吊销等单次业务动作 | 默认宽 480px，传入数值 `width` 后统一限制在视口宽度减 32px 以内。默认禁止遮罩关闭，提交期间锁定确认、取消、关闭按钮和 Esc | `GameFrameX.Admin.Unified.Vue/src/views/application/commerceCenter/gamePlayerOrderFulfillment/component/ActionDialog.vue` |
| 独立 `Dialog` | 只读详情、一次性密钥展示、需要专用步骤的复杂流程 | 宽度使用 `min(Npx, calc(100vw - 32px))`，危险操作仍须遵守分级确认规则 | `GameFrameX.Admin.Unified.Vue/src/views/application/clientDelivery/gameAppOpenAccess/component/SecretDialog.vue` |
| 右侧 `Drawer` | 只读长详情/Diff 对比、需对照主列表的边查边处置面板、文件预览、集群状态 | 右侧滑出，桌面宽 `40vw–60vw`（窄屏自适应全宽），不打断原列表筛选上下文 | `GameFrameX.Admin.Unified.Vue/src/views/application/audit/logDiff/component/DetailDrawer.vue`、`GameFrameX.Admin.Unified.Vue/src/views/application/gmCenter/reportCase/component/HandleDrawer.vue`、`GameFrameX.Admin.Unified.Vue/src/views/application/noticeCenter/mail/gameMailEntity/component/InfoDrawer.vue` |
| 独立页面 / 向导页 | 多步骤极高危流程（创建→Dry-Run→双人复核→执行）、大型系统配置单页 | 独立路由菜单或明确步骤状态机，提供刷新恢复与执行报告留痕 | `GameFrameX.Admin.Unified.Vue/src/views/application/serverCenter/gameAreaMerge/index.vue`、`GameFrameX.Admin.Unified.Vue/src/views/application/serverCenter/gameAreaProvision/index.vue`、`GameFrameX.Admin.Unified.Vue/src/views/platform/system/platformLoggingConfig/index.vue` |

**动作弹窗契约**

- 使用 `v-model:visible` 控制显示，传入 `title` 和 `:onSubmit`。回调返回 `Promise<boolean>`，仅 `true` 关闭并触发 `success`。校验未通过、放弃复核、请求过期均返回 `false`。异常保留输入，错误提示由业务层或请求拦截器负责。
- 默认插槽承载对象摘要、警示和字段。原生表单通过插槽的 `submit` 处理回车，复用确认按钮的防重和禁用判断。插槽的 `submitting` 可用于锁定关联动作。
- 业务方通过 `confirmLabel`、`confirmIcon`、`confirmSeverity` 和 `confirmDisabled` 配置确认按钮。L3 按 §11 展示影响范围并执行强确认。权限、接口、区服请求有效性和理由校验归业务组件。用 `@success` 刷新列表，用 `@cancel` 清理输入。

### 9.2 表单分组与必填校验规则
- **分组阈值**：
  - `< 7` 个字段：单列顺序排布，不强加分组线；
  - `7–15` 个字段：使用 `BaseEditDialog` 配套组件 `GameFrameX.Admin.Unified.Vue/src/components/base-edit-dialog/FieldGroup.vue`（`variant="divider"` 或 `fieldset`）按业务域分组，共用 `--bed-columns` / `--bed-gap` 对齐标签列；
  - `> 15` 个字段或包含多个大段 JSON/多语言数组：必须分 `FieldGroup` 且显式开启 `scrollable`，必要时按业务模块拆 Tab 或改独立页面。
- **必填星号唯一来源**：所有必填字段的 `*` 统一由 `GameFrameX.Admin.Unified.Vue/src/components/form-label/index.vue` + `useRequiredFields(props.rules)`（或显式 `required` prop）渲染，禁止在 i18n 文案里手拼 `*`。
- **字段壳与错误展示**：优先复用 `GameFrameX.Admin.Unified.Vue/src/components/crud-form-fields/`（`TextField.vue`、`TextareaField.vue`、`SelectField.vue`）；校验失败在字段正下方以 `<Message v-if="invalid" severity="error" size="small" variant="simple">` 持久提示，直至用户修正。
- **新增默认值与乐观锁**：
  - 新增模式未显式指定 `IsEnabled` 时由 `applyDefaultIsEnabledForAdd` 自动置 `false`，防止新建记录误直接上线；
  - 编辑与删除载荷必须保留 `rowVersion` 乐观锁字段（审计字段由 `stripAuditFields` 自动剥离）；发生 HTTP 409 冲突或任何提交报错时，弹窗必须保持打开且不得丢失用户已填内容。

### 9.3 搜索区 `SearchForm` 规则
- 常用筛选条件控制在首行 2–4 项；其余低频条件标记 `advanced: true` 收进「高级」折叠面板。
- 存在明确查询条件的业务 CRUD 页必须显式传 `:defaultSearchKey="false"`，仅显式支持模糊搜索的页面（如审计日志四页）保留默认关键词框。
- 所有查询/分页/过滤请求一律使用 `POST` body，严禁 GET 拼 query 参数（`check:api` `api-query-get` 强拦）。

---

## 10. 标准页面模板

新建页面必须优先从以下 5 类标准模板选型，避免凭空造全新布局：

### 模板 1：标准 CRUD 列表页（最高频）
- **结构**：顶部 `Card`（`SearchForm`） + `8px` 间距 + 主 `Card`（`CrudDataTable` 声明式 `:columns` + 显式 `showGridlines stripedRows` + `v-block-loading` + 分页） + `BaseEditDialog`。
- **关键契约**：`authPrefix` 贯通搜索新增、导出、行内操作；编辑权限固定 `${authPrefix}:update`；删除走 `useCrudTable.onDelete`（自带行名拼接与 `type: 'danger'` + `onAccept` 防连点）。
- **参考源码**：`GameFrameX.Admin.Unified.Vue/src/views/application/commerceCenter/webShop/index.vue`、`GameFrameX.Admin.Unified.Vue/src/views/application/clientDelivery/gameAppOpenAccess/index.vue`。

### 模板 2：指标汇总 + 明细列表页
- **结构**：顶部 `SearchForm` 卡 + 指标汇总卡（显式 `display: grid` + 响应式 `.grid-cols-4`/`.grid-cols-2` + `.tabular-nums` + 独立加载与失败占位 `—`） + 明细 `CrudDataTable` 卡。
- **关键契约**：汇总请求与列表查询共享过滤条件，刷新时同步更新；汇总失败不得静默显示 `0` 误导为无流水，须显示 `—` 与可重试错误提示。
- **参考源码**：`GameFrameX.Admin.Unified.Vue/src/views/application/dashboard/home/index.vue`（概览卡基准）、`GameFrameX.Admin.Unified.Vue/src/views/application/commerceCenter/gamePlayerOrder/index.vue`（汇总+明细结构，存量待按本规范补齐显式 grid、加载/错误态与 `numeric: true`）。

### 模板 3：高风险运营账本与处置页
- **结构**：`SearchForm` + `CrudDataTable`（状态机门禁 `visible` 函数严格限定每行可执行动作） + 只读 `DetailDialog`/`Drawer` + 危险动作 `BaseActionDialog`（含影响对象回显、`<Message severity="warn|error">` 不可逆提示、操作原因必填与 `:loading` 防连点）。
- **参考源码**：`GameFrameX.Admin.Unified.Vue/src/views/application/noticeCenter/mail/mailCampaignEntity/index.vue`、`GameFrameX.Admin.Unified.Vue/src/views/application/playerCenter/gamePenaltyEntity/index.vue`、`GameFrameX.Admin.Unified.Vue/src/views/application/gmCenter/reportCase/index.vue`。

### 模板 4：多步骤高危运维向导页
- **结构**：页头说明与主操作按钮 + 计划列表 + 状态驱动向导弹窗/面板（创建计划 → Dry-Run 影响明细表 → 审批人/复核人双人分离 → 备份标识与显式勾选确认 → 执行与失败可恢复重试）。
- **参考源码**：`GameFrameX.Admin.Unified.Vue/src/views/application/serverCenter/gameAreaMerge/index.vue`、`GameFrameX.Admin.Unified.Vue/src/views/application/serverCenter/gameAreaProvision/index.vue`。

### 模板 5：受控配置页与树形结构页
- **受控配置页**：按功能分组展示受控表单（禁裸 JSON 替代受控字段），敏感凭据掩码展示「已配置 N 条」且留空不覆盖原值，保存按钮受 `v-auth` 控制（参考：`GameFrameX.Admin.Unified.Vue/src/views/platform/system/platformLoggingConfig/index.vue`、`GameFrameX.Admin.Unified.Vue/src/views/platform/system/platformPasswordPolicyConfig/index.vue`）。
- **树形列表页**：后端返回嵌套 `children` 时使用 PrimeVue `TreeTable`（禁止强塞 `CrudDataTable`），默认展开可折叠，插槽读 `node.data`，时间列用 `formatUnix`（参考：`GameFrameX.Admin.Unified.Vue/src/views/platform/system/menu/index.vue`）。

---

## 11. 游戏运营交互

### 11.1 前端筛选、后端应用授权隔离与并发请求保护
- **职责边界（严禁混淆）**：
  - 顶栏 `ServerSelector`（`GameFrameX.Admin.Unified.Vue/src/components/server-selector/ServerSelector.vue` + `useServerStore`）及页内 `mode="local"` 仅属于**前端视图与查询筛选**，用于缩小运营人员当前观察范围，**不是后台授权机制**；
  - 真实数据可见性与写操作越权防护一律由后端授权层兜底：多应用授权隔离下由 `GameFrameX.Admin.Unified.Api/GameFrameX.Core/Service/Application/ApplicationAuthorizationService.cs` 结合 `X-Application-Id` 直查数据库成员与角色授权（规范见 `gfx-doc/decisions/2026-12-12-application-access-isolation.md`），无授权或越应用请求直接拒绝且不披露对象是否存在。
- **防过期响应覆写**：切换区服/筛选条件或应用上下文时，必须记录请求版本/序号，晚到的旧上下文响应直接丢弃，严禁覆写当前页面数据。
- **撤权与空上下文**：当无可用区服，或应用授权被撤销后下一次请求收到拒绝时，前端必须立即清除当前页列表、详情抽屉与选择状态，展示明确空态/无权限提示，不保留旧作用域残留数据。

### 11.2 权限闭环规则
- **三层一致**：后端动态菜单树控制可见导航 + 前端权限控制（`v-auth` 隐藏按钮 / `auth()` & `hasAnyAuth()` 配合 `v-if` 控制列与区域挂载）+ 后端端点最终鉴权。
- **严禁未注册指令与错误后缀**：仅使用已注册的 `v-auth`（`GameFrameX.Admin.Unified.Vue/src/directive/authDirective.ts`，支持单串或数组任一命中，无权限时置 `el.style.display = 'none'`），禁用 `v-auths`/`v-auth-all`；条件渲染使用 `auth()` / `hasAnyAuth()`（`GameFrameX.Admin.Unified.Vue/src/utils/authFunction.ts`）；编辑动作权限码后缀固定 `:update`，不可造 `:edit`；新增权限码必须同步后端菜单种子并通过 `pnpm run check:permissions`。

### 11.3 危险操作四级确认矩阵（本地扩展自 Ant Design 反馈与确认规范）

| 风险等级 | 典型游戏运营操作 | 强制交互要求 |
|---|---|---|
| **L1 低危可逆** | 保存草稿、切换筛选项、刷新统计、导出只读报表 | 直接执行或轻量确认 + Toast 反馈 |
| **L2 常规破坏/单目标写操作** | 删除单条配置、单玩家封禁/解封、单区服停服/重启、单笔订单补发 | 调用 `showConfirm(msg, title, { type: 'danger', onAccept })`（已实现基础设施：`group: 'danger'` + `p-button-danger` + `acceptProps.loading`）；**文案必须带出目标实体标识**（玩家账号/UID、区服名+ID、订单号+金额） |
| **L3 广播/批量/不可逆操作** | 平台配置批量删除、区服/全服运营邮件发布与撤回、批量封禁/发奖、机器凭证吊销 | 专用确认 `BaseActionDialog`（`:dismissableMask="false"`）：展示与场景匹配的**影响范围摘要**（平台全局警示 vs 目标应用/区服/全服与预估命中数、数量与代表对象/附件清单）+ `<Message severity="error\|warn" :closable="false">` 不可逆说明 + 操作原因必填或强确认门禁（勾选/输入确认词后启用确认键）+ 确认按钮 `severity="danger"`（撤回等可用 `warn`）并绑定 `:loading` + 执行后给出与后端契约匹配的结果反馈 |
| **L4 生产级极高危基础设施** | 合服、清档、核心数据迁移 | 独立多步向导：Dry-Run 影响报告 + 申请与复核双人分离（禁止同人自批）+ 备份标识与显式勾选确认 + 执行状态轮询与审计留痕 |

### 11.4 资金、道具与密钥安全交互
- **奖励/道具载荷**：所有 `itemsJson` / `attachmentsJson` / `rewardItemsJson` 必须经 `GameFrameX.Admin.Unified.Vue/src/components/reward-items-editor/rewardItems.ts` 归一化与序列化（读取转 camelCase，落库维持跨端 PascalCase），雪花 ID / ItemId 字符串原值透传，禁止 `Number()` 转换。
- **金额与单位**：金额列和确认弹窗必须明确单位（分/元）及币种，必要时同时标注格式化数值，防止「100 分误看成 100 元」导致错发或误赔。
- **一次性密钥**：机器凭证 `AccessSecret` 等密钥仅在签发/轮换响应时经独立 `GameFrameX.Admin.Unified.Vue/src/views/application/clientDelivery/gameAppOpenAccess/component/SecretDialog.vue` 一次性明文展示（提供一键复制与「关闭后不可再查」警示）；列表、详情与导出中永久禁止输出明文。
- **时间精确性**：运营审计、订单支付、活动生效、封禁到期等业务时间一律显示 24 小时制绝对时间（`YYYY-MM-DD HH:MM:SS`），不得仅用「刚刚/2 小时前」模糊展示。

---

## 12. 可视化

- **技术选型**：图表统一使用 ECharts `6.1.0`（复杂统计/趋势/分布）或 PrimeVue `Chart`（基于 `chart.js@4.5.1` 的轻量图）；禁止引入 AntV / ApexCharts / Highcharts 等额外图表库。
- **配色规范**：必须从 `GameFrameX.Admin.Unified.Vue/src/theme/colors.ts` 读取色板——第一数据系列固定为 `BRAND_BLUE`（`#03538f`，即 `CHART_SERIES_COLORS[0]`），多系列按 `CHART_SERIES_COLORS` 顺序取色；坐标轴文字与网格线按 `themeConfig.isIsDark` 切换 `CHART_AXIS_COLORS.light` / `CHART_AXIS_COLORS.dark`。
- **生命周期与暗色重绘**（参照 `GameFrameX.Admin.Unified.Vue/src/views/application/dashboard/home/components/HomeTrendChart.vue`）：
  - 初始化传 `echarts.init(el, isDark ? 'dark' : '')` 且 `backgroundColor: 'transparent'`，融入纸面卡片；
  - `watch(() => themeConfig.value.isIsDark)` 触发释放与重绘；
  - 使用 `ResizeObserver` 监听容器宽高变化调用 `chart?.resize()`；
  - `onUnmounted` 必须 `resizeObserver?.disconnect()` 与 `chart?.dispose()` 防止内存泄漏。
- **视觉降噪与边界态**：
  - 单系列趋势图隐藏冗余图例（由卡片标题承载语义），弱网格、隐藏多余轴刻度、Tooltip 数值保持千分位与单位；
  - 数据未加载/接口失败时不可绘制全 0 假曲线，必须展示加载占位或空态/失败重试区；
  - 宽图表在窄屏（`<640px`）上方挂载 `<NarrowScreenHint />`。

---

## 13. 暗色

### 13.1 暗色实现机制（源码真实）
- `GameFrameX.Admin.Unified.Vue/src/main.ts` 配置 `darkModeSelector: '.dark'`；`themeConfig.isIsDark` 持久化于 Pinia store，由 `GameFrameX.Admin.Unified.Vue/src/App.vue` 挂载与顶栏 `GameFrameX.Admin.Unified.Vue/src/layout/navigationBars/topBar/UserDropdown.vue` 切换时经 `classList.add('dark')` / `classList.remove('dark')` 控制。
- 11 阶品牌色板 `brandPrimaryPalette`（`50–950`，`500 = #03538f`）在亮暗两态共用，暗色下 Aura 语义层自动将主色提亮至 `400` 档（`#3374a4`）以保障暗底可读性。

### 13.2 暗色表面与对比度规则（对齐 WCAG 2.1/2.2 AA）
- **全部走语义令牌**：背景用 `var(--p-content-background)`、边框用 `var(--p-content-border-color)`、悬浮用 `var(--p-content-hover-background)`、文字用 `var(--p-text-color)` / `var(--p-text-muted-color)`。
- **混色基准防反白（关键实踩坑）**：派生底纸/强调底必须以会随主题翻转的 `var(--p-content-background)` 为基底（例如 `SplitterLayout.vue` 的 `color-mix(in srgb, var(--p-content-background) 90%, var(--p-primary-400))`），禁止把 `var(--p-surface-50)` 与不翻转的 `var(--p-primary-50)` 直接混色当暗色底面。
- **禁止亮色硬编码块**：严禁在业务组件中使用 `bg-yellow-50`、`bg-orange-50`、`bg-white`、`#ffffff`、`color: #fff`（Dialog `#header` 历史白字隐身坑）或 PrimeFlex 3 遗留类 `surface-100`/`surface-ground`/`text-color-secondary`；警告/信息块统一改用 PrimeVue `<Message severity="warn|info|error">`。
- **对比度与双主题验收（严格按 WCAG 2.1/2.2 SC 1.4.3）**：
  - 常规正文（含 `12px`/`14px`/`16px` 及 `14px` 粗体标签）对比度 ≥ **`4.5:1`**；
  - 大号文本（**`18pt` 常规 ≈ `24px` 常规，或 `14pt` 粗体 ≈ `18.67px` 粗体**）与非文本交互图形/图标对比度 ≥ **`3:1`**，严禁将 `14px` 粗体或 `18px` 常规文字误按大字 `3:1` 放行；
  - ECharts 与自定义 SVG 须同步响应暗色切换。

---

## 14. 响应式与无障碍

### 14.1 响应式三档断点体系（真源：`GameFrameX.Admin.Unified.Vue/src/theme/breakpoints.scss`）

| 断点名 | CSS 变量 | 语义 | SCSS Mixin 用法 |
|---|---|---|---|
| `sm` | `--bp-sm: 640px` | 手机 / 窄屏 | `@include bp-down(sm)`（`≤639px`）/ `@include bp-up(sm)`（`≥640px`） |
| `md` | `--bp-md: 768px` | 小平板 / 表格次要列裁切线 | `@include bp-down(md)`（`≤767px`）/ `@include bp-up(md)`（`≥768px`） |
| `lg` | `--bp-lg: 1024px` | 桌面常驻侧栏 ↔ 移动抽屉切换线 | `@include bp-down(lg)`（`≤1023px`）/ `@include bp-up(lg)`（`≥1024px`） |

- **体系唯一性**：新代码禁止新写体系外媒体查询像素（如 `480px`、`900px`、`1000px`）；JS 侧视口判断统一用 `useMediaQueryMatch` composable（`GameFrameX.Admin.Unified.Vue/src/composables/useMediaQueryMatch.ts`），移动端壳层判定一律使用严格 `< 1024`（不用 `<=`）。
- **窄屏适配契约**：
  - 弹窗宽度一律 `min(Npx, calc(100vw - 32px))`；`BaseEditDialog` 在 `≤640px` 塌缩为单列且底栏按钮 `min-height: 44px`；
  - 顶部 Toast 已由 `GameFrameX.Admin.Unified.Vue/src/theme/primevue-overrides.scss` 全局限定 `max-width: calc(100vw - 40px)` 防右侧裁切；
  - `CrudDataTable` 窄屏保持横向滚动 + 右侧冻结操作列（`bp-down(sm)` 下隐藏 `.crud-action-label` 仅留图标并扩热区至 `36×36px`）；新建列表页按「核心列 `responsivePriority: 1`、次要列 `responsivePriority: 2`」标注（`<768px` 自动隐藏次要列，导出不受影响）；
  - 富文本（`GameFrameX.Admin.Unified.Vue/src/components/rich-editor/index.vue` 已内置组件级降级）/ Monaco / ECharts / 签名画板等复杂控件在窄屏挂载 `<NarrowScreenHint />`（`GameFrameX.Admin.Unified.Vue/src/components/narrow-screen-hint/index.vue`；组件级已内置的禁止在消费页重复叠放）。

### 14.2 无障碍（WCAG 2.1/2.2 AA）底线
- **对比度阈值**：遵循 §13.2 定义——常规文本 ≥ `4.5:1`，大字（`18pt` ≈ `24px` 常规或 `14pt` ≈ `18.67px` 粗体）与交互边界/图标 ≥ `3:1`。
- **键盘导航**：交互触发器优先原生 `<button type="button">`（避免可点击 `<div>`/`<span>` 漏键盘）；不可替换容器时必须补 `role="button" tabindex="0"` + `Enter`/`Space` 监听，并提供可见 `:focus-visible` 描边。
- **PrimeVue Popover 锚定与插槽**：触发器禁止放进 PrimeVue `Popover` 的 default slot（不可见）；调用 `popover.show(event)` / `toggle(event)` 必须传原生事件锚点，关闭时焦点回归触发器。
- **读屏语义**：
  - 纯图标按钮必配国际化 `:aria-label`；弹层/菜单触发器加 `:aria-haspopup` 与 `:aria-expanded`；
  - 异步加载容器标 `:aria-busy`；状态提示用 `role="status"`、错误告警用 `role="alert"`；
  - 字段帮助说明须通过 `FieldHelp` 作用域插槽 `v-slot="{ descriptionId }"` 显式绑定输入控件 `:aria-describedby="descriptionId"`（或由 `FormHelpText :id` 对应关联）；
  - 所有 `<img>` 显式声明 `alt`（信息图写语义文案，装饰图写 `alt="" aria-hidden="true"`）。
- **减弱动态效果**：`GameFrameX.Admin.Unified.Vue/src/theme/primevue-overrides.scss` 已全局声明 `@media (prefers-reduced-motion: reduce)` 将过渡与动画压缩至 `0.01ms`，禁止任何页面或脚本绕开。

---

## 15. 禁止事项

以下条款在代码审查与 AI 验收中属于**硬红线**，命中即打回：

1. **禁止引入第二 UI 框架或升级 PrimeVue 5.x**：不得引入 Element Plus / Ant Design Vue / Tailwind CSS，不得擅自解锁 Prime 系 7 包版本。
2. **禁止使用 Tailwind 假类名与误用 PrimeFlex `.grid`**：禁止 `items-center` / `flex-col` / `justify-between`；禁止把 PrimeFlex `.grid` 直接配 `.grid-cols-2/4` 而不显式声明 `display: grid`。
3. **禁止写错 PrimeVue `severity`**：严禁写 `severity="warning"`（必须 `warn`，`check:frontend` 强拦）；严禁给 `<Message>` 写 `severity="danger"`（必须 `error`）；严禁给 `showConfirm` 传 `type: 'warning'`（仅支持 `'default' | 'danger'`）。
4. **禁止硬编码颜色与遗留变量/类**：禁止业务样式写死 `#03538f`、`#ffffff`、`color: #fff`、`bg-yellow-50`、`bg-orange-50`；禁止使用 `--p-surface-ground`、`--text-color-secondary`、`surface-100`、`surface-card`、`surface-ground`、`text-color-secondary`。
5. **禁止 `<Select>` 误写 `filterable` 或省略 `filter`**：非极简选项下拉必须用 PrimeVue `filter` prop；禁用回显不得沦为 placeholder 空白。
6. **禁止裸 `<InputText type="password">`** ：密码输入统一用 `<Password :feedback="false" toggleMask class="w-full">`。
7. **禁止在 `GameFrameX.Admin.Unified.Vue/src/views/**` 直接调用 `useEditDialog`**：标准编辑弹窗一律复用 `BaseEditDialog`，单次业务动作复用 `BaseActionDialog`，只读展示和复杂向导按 §9.1 选型。
8. **禁止高危操作无分级保护**：删除/封禁/停服/重启/补发/发布/撤回/批量破坏操作严禁无确认直调；L2 操作调用 `showConfirm` 禁止省略 `{ type: 'danger', onAccept }` 与目标对象标识；L3 专用确认 `BaseActionDialog` 禁止省略范围摘要、`:dismissableMask="false"`、强确认门禁与确认按钮 `severity="danger"`（或 `warn`）及 `:loading`。
9. **禁止图标与动作语义错配**：不得把编辑笔图标用于封禁/开服、播放图标用于停服，或混写 `pi-*` 与 `fa-*`。
10. **禁止查询类接口使用 GET 传参**：所有 `page`/`list`/`query`/`search`/`filter` 接口一律 `POST` body（`check:api` 强拦）。
11. **禁止硬编码中文与 5 语失步**：所有用户可见文字、按钮、错误、空态、`aria-label` 必须走 5 语 i18n（`zh-cn`/`en`/`zh-tw`/`ja`/`ko`），禁止复活已废弃的 `game.` i18n 命名空间（现为 `gameBusiness.`）。
12. **禁止未注册权限指令、混淆筛选与授权或错写权限后缀**：禁止 `v-auths` / `v-auth-all`；禁止把前端 `ServerSelector` 当成后台授权；禁止把编辑按钮权限写成 `:edit`（必须是 `:update`）。
13. **禁止对雪花长 ID 使用 `Number()` 转换**：长整型 ID 全链路保持字符串透传，防 JS 精度丢失。
14. **禁止业务层重复弹错与明文泄露凭据**：不得对拦截器已处理的失败响应二次 `showError`；不得在列表、详情、日志或导出中回显明文凭据或 `AccessSecret`。
15. **禁止绕开无障碍与减弱动效**：不得移除 `alt`、`aria-label`、`aria-describedby`、`:focus-visible` 或覆盖 `prefers-reduced-motion` 全局规则；不得将 `14px` 粗体或 `18px` 常规文字误按 WCAG 大字 `3:1` 放行；不得在无 `lang="scss"` 的 `<style>` 块里使用 `$z-index-*` 或 `@include bp-*`。
16. **禁止以构建或 curl 替代真实浏览器验收**：任何影响用户可见行为的变更必须通过真实 Edge 浏览器 e2e 验证与截图留证。

---

## 16. AI 开发与验收

### 16.1 开发前必读与决策顺序
AI Agent 在新建或修改前端 UI 前，必须按顺序完成以下核对：
1. 阅读根 `AGENTS.md`、本文件 `DESIGN.md`（从任意子目录用 `"$(git rev-parse --show-toplevel)/DESIGN.md"` 定位）、`gfx-doc/agent-handbook/INDEX.md`、`gfx-doc/dev/frontend-admin/spec.md`（若主工作区的 `gfx-doc` 软链不可用，改读 Vault `${GFX_VAULT:-$HOME/Documents/ObsidianWork/GameFrameX}/Admin/gfx-doc/` 对应文件；若涉及登录页再读 `GameFrameX.Admin.Unified.Vue/DESIGN.md`）。
2. 确认目标页面归属 9 根运营中心目录之一，且不触碰 SuperAdmin 专属 `全局配置` 边界。
3. 从 §10 五类标准模板选型，确认是否复用 `SearchForm` + `CrudDataTable`（显式 `showGridlines stripedRows`）+ `BaseEditDialog`（长表单显式 `scrollable`）+ `FieldHelp` + `ServerSelector`。
4. 涉及新增菜单、路由、权限码或错误码时，先核对后端 `GlobalMenuSeedData` 与 `ErrorCode` 契约再写前端。

#### 接口 DTO 命名与前端契约（强制）

- 新增及重构的业务接口 DTO 统一按 `模块名 + 操作名 + Request/Response` 使用 PascalCase 命名。模块名采用完整业务名，操作名表达对外业务动作，省略 `Async` 和 HTTP 动词。示例为 `GamePlayerOrderCreateRequest`、`GamePlayerOrderCreateResponse`、`GamePlayerOrderPageRequest`、`GamePlayerOrderDetailResponse`。
- 模块名在前，不使用 `CreateGamePlayerOrderRequest`、`PageGamePlayerOrderEntityRequest`、`GamePlayerOrderResponse` 等倒序、混入持久化类型或缺少操作名的写法。每个 C# 顶层 DTO 独立成文件，文件名与类型名一致。
- 通用分页容器、主键请求和操作回执直接复用。`Dto/` 中的嵌套模型以内容名替代操作名，保留方向后缀，如 `GamePlayerOrderPlayerOptionResponse`。内部快照放在 `Dto/` 之外，如 `GamePlayerOrderRewardSnapshot`。相同契约由多个动作共用时采用准确的公共操作名，禁止为改名复制模型。
- 后端契约是命名来源。接口变更同步刷新 OpenAPI、重新生成前端客户端并更新调用方和契约测试。禁止手改生成类型或另建同义别名。第三方固定协议字段遵循外部契约。

### 16.2 AI 编码逐项自检表
提交前逐项核查（新建/改造页面强制全部满足，存量页面按触碰范围渐进收敛）：
- [ ] **色彩与暗色**：全量 `--p-*` 令牌，11 阶品牌色（`50–950`，`500 = #03538f`）源自 `brand.ts`，无硬编码色值、无 `surface-100`/`text-color-secondary`/`bg-yellow-50` 等亮色遗留；`<Message>` 用 `error`、`<Button>`/`<Tag>` 用 `danger`、无 `warning`；对比度满足 WCAG 2.1 AA（正文 ≥ 4.5:1，大字 18pt/24px 常规或 14pt/18.67px 粗体 ≥ 3:1）；图表取色来自 `colors.ts` 且监听 `isIsDark`。
- [ ] **排版与数字**：最小字号 ≥ 12px，无新增 13px 杂轨；所有可比数值与声明式纯数字业务 ID 列设 `numeric: true`（`th`/`td` 右对齐、`td` 含 `.tabular-nums`）；混合编号/密钥/JSON 用 `.font-mono`；时间戳用 `formatUnix` + `.tabular-nums`。
- [ ] **布局与断点**：CSS Grid 显式 `display: grid`，零 Tailwind 假类名；断点走 `bp-up`/`bp-down`（`<style scoped lang="scss">`）；弹窗宽 `min(Npx, calc(100vw - 32px))`；跨层 `z-index` 用 `$z-index-*`。
- [ ] **表单与组件**：必填星号由 `FormLabel` + `useRequiredFields` 渲染；非琐碎 `<Select>` 带 `filter`；密码用 `<Password toggleMask>`；`FieldHelp` 通过 `v-slot="{ descriptionId }"` 绑定输入控件 `:aria-describedby="descriptionId"`；图标从 `GameFrameX.Admin.Unified.Vue/src/utils/icons.ts` 或标准 `fa-solid` 且语义准确。
- [ ] **表格与状态**：声明式 `:columns`（10 字段契约），显式透传 `showGridlines stripedRows`，敏感列标 `sensitive: true`，新表标注 `responsivePriority`；区分无数据、筛选无结果与接口失败；局部加载用 `v-block-loading`。
- [ ] **运营安全**：权限三层闭环（`v-auth` / `auth()` / 后端 seed 与应用授权隔离，不混淆前端筛选）；L2/L3/L4 危险操作符合 §11.3 分级确认与防连点；5 语 i18n 同步且无新增硬编码中文。

### 16.3 静态门禁与真浏览器验收命令

在 `GameFrameX.Admin.Unified.Vue/` 目录下执行：

```bash
# 1. 静态与单元门禁（聚合入口）
pnpm run quality
# 等价于依次执行：
# pnpm run lint && pnpm run typecheck && pnpm run test:unit && pnpm run build && pnpm run check:frontend

# 2. 涉及 e2e 用例改动时执行 e2e 静态检查
pnpm exec tsc --noEmit -p e2e/tsconfig.json
pnpm exec eslint -c e2e/eslint.config.mjs e2e/tests

# 3. 用户可见改动必须执行真实系统 Edge 浏览器回归（不得以 build/curl/SQL 替代）
pnpm run test:e2e tests/<目标用例>.e2e.ts
```

**真浏览器验收必核证据（对齐 `AGENTS.md` Verification Standard）**：
1. 真实表单登录 + 渲染侧边栏真实点击导航（`navigateByMenu`），禁止 hash 直达伪造通过；
2. 路由记录器证明页面自身真实 API 请求发出并返回成功信封（`code === 0`）；
3. DOM 断言目标数据、`th`/`tbody`/`td` 三层对齐与等宽数字、表单校验拦截、`FieldHelp` 展开后输入控件 `aria-describedby` 关联，以及危险确认交互符合预期；
4. 在亮色与暗色（`.dark`）双主题下核查无白字隐身、无刺眼亮色块、无横向溢出且对比度达标；
5. 证据自动落盘于 `GameFrameX.Admin.Unified.Vue/e2e/.e2e/`（`shot(page, '<label>')` 截图 + `report.json` + HTML 报告）。
6. 纯文档、静态规则或脚本治理（不改变任何渲染 UI 与运行时行为）可依 `gfx-doc/dev/frontend-admin/spec.md` 的 `Browser Verification` 节（`gfx-doc` 软链不可用时读取 Vault `${GFX_VAULT:-$HOME/Documents/ObsidianWork/GameFrameX}/Admin/gfx-doc/dev/frontend-admin/spec.md`）豁免浏览器 e2e，但必须提供独立可重跑校验脚本、基准路径/版本信息与逐项原始输出留证。

---

## 运营场景落地示例（已实现 / 新增要求 / 对应验收方法）

> 以下 4 类示例直接锚定 GameFrameX Admin 真实运营高频场景，清晰区分「仓库当前已实现」「本规范起新建/改造强制新增要求」与「可复现验收方法」。

### 示例 A：玩家查询与编辑（参考 `GameFrameX.Admin.Unified.Vue/src/views/application/playerCenter/gameUserEntity/index.vue` 与 `GameFrameX.Admin.Unified.Vue/src/views/application/playerCenter/gameUserEntity/component/EditDialog.vue`）

#### 已实现
- **真实菜单与路由**：后端种子 `GameFrameX.Admin.Unified.Api/GameFrameX.Application/SeedData/System/GlobalMenuSeedData.Player.cs`（L35–36、L82–92）与前端 i18n `GameFrameX.Admin.Unified.Vue/src/i18n/pages/menu/zh-cn.ts`（L59、L65）定义的菜单路径为 **「玩家 → 游戏用户」**（`Path: /playerCenter/gameUserEntity`，`Component: /playerCenter/gameUserEntity/index`）。
- 列表页已复用 `SearchForm`（显式 `:defaultSearchKey="false"`，常用筛选 `id`/`userName`，高级筛选 `status`/`name`）+ `CrudDataTable`（声明式 `:columns`、`v-block-loading="loading"`、显式 `showGridlines stripedRows`、`authPrefix="gameUserEntity"`、`showIdColumn`）+ `useCrudTable` + `usePrimeTablePage`，分页调用 `POST /api/gameUser/page`（`GameFrameX.Admin.Unified.Vue/src/api/gameUser/index.ts` L149–156）。
- **编辑弹窗挂载现状**：`GameFrameX.Admin.Unified.Vue/src/views/application/playerCenter/gameUserEntity/index.vue` L32 已挂载 `<editDialog>`（对应 `GameFrameX.Admin.Unified.Vue/src/views/application/playerCenter/gameUserEntity/component/EditDialog.vue`，复用 `BaseEditDialog`、`TextField`、`FormLabel`、`FormField`、`FieldHelp`、`Select filter`、`<Message severity="error">`），但**列表页当前未向 `CrudDataTable` 传入 `:actions="{ edit }"`（无触发编辑的界面入口）**，且 `GameFrameX.Admin.Unified.Vue/src/views/application/playerCenter/gameUserEntity/component/EditDialog.vue` L2 当前将 `:addApi` 与 `:updateApi` 均指向 `gameUserUpdatePost`。
- **现有权限种子现状**：`GlobalMenuSeedData.Player.cs`（L194–355）与 `GameFrameX.Admin.Unified.Vue/scripts/permission-keys.txt`（L253–259）当前仅包含 `gameUserEntity:{add,addByMail,ban,detail,page,selectString,unseal}`，**尚未登记 `gameUserEntity:update`**；封禁/解封行内动作已通过 `customActions` 绑定 `auth: 'ban'` / `'unseal'` 及行级状态 `visible` 门禁。

#### 新增要求
- **补齐编辑能力的前置权限链（改页面前必须先齐备，本次仅规范不改代码）**：
  1. **新增权限键**：按项目 `<entityName>:<operation>` 约定且编辑固定后缀 `:update`，新增权限键 **`gameUserEntity:update`**（禁止 `:edit`）；
  2. **后端按钮种子登记**：在 `GameFrameX.Admin.Unified.Api/GameFrameX.Application/SeedData/System/GlobalMenuSeedData.Player.cs` 下 `Pid = StableSeedId.Menu("route:gameUserEntity")` 新增 `MenuTypeEnum.Button` 种子行，`Key = "gameUserEntity:update"`、`Permission = MenuSeedRouteName.Of<GameUserService>(nameof(GameUserService.UpdateAsync))`；
  3. **角色授权分配**：确保目标管理员角色（如默认 `sys_admin` 或自定义运营角色）获授 `gameUserEntity:update` 权限，并同步更新 `GameFrameX.Admin.Unified.Vue/scripts/permission-keys.txt` 通过 `pnpm run check:permissions`；
  4. **前端接入编辑入口**：列表页通过 `CrudDataTable` `:actions="{ edit }"` 接入编辑动作，`GameFrameX.Admin.Unified.Vue/src/views/application/playerCenter/gameUserEntity/component/EditDialog.vue` 区分新增（如走 `MailDialog` 或独立 `addApi`）与编辑（`updateApi: gameUserUpdatePost`，保留 `rowVersion` 乐观锁透传），`FieldHelp` 通过 `v-slot="{ descriptionId }"` 绑定控件 `:aria-describedby="descriptionId"`。
- **状态语义分级**：玩家状态列 `Tag` 必须按状态映射 `severity`（正常=`success`、封禁=`danger`、异常/冻结=`warn`），禁止所有状态同为默认主色蓝。
- **危险封禁/解封升级为 L2 确认**：封禁按钮使用 `severity: 'danger'` 与 `fa-solid fa-lock` 图标（解封用 `fa-solid fa-lock-open` + `warn`）；`showConfirm` 必须传入 `{ type: 'danger', onAccept: () => ... }`，且确认文案必须带出目标玩家账号与 UID（如「确认封禁玩家【account / UID】？」），防止误封相邻行。
- **数字/时间与移动端分级**：`createdTime` 启用 `.tabular-nums`；次要列（如创建时间、备注）标 `responsivePriority: 2`；枚举字典在 `onMounted` 加载一次，不随每次分页查询重复拉取。
- **筛选无结果区分**：有筛选条件查询返回 0 条时，提示「未找到匹配的玩家」并提供一键重置筛选操作。

#### 对应验收方法
1. **权限与静态前置核查**：核验后端 `GameFrameX.Admin.Unified.Api/GameFrameX.Application/SeedData/System/GlobalMenuSeedData.Player.cs` 已存在 `gameUserEntity:update` 种子并已授予测试角色、`GameFrameX.Admin.Unified.Vue/scripts/permission-keys.txt` 已同步；检查 `SearchForm` 含 `:defaultSearchKey="false"`、`Select` 含 `filter`、`GameFrameX.Admin.Unified.Vue/src/views/application/playerCenter/gameUserEntity/component/EditDialog.vue` 走 `BaseEditDialog` 且 `showConfirm` 含 `{ type: 'danger', onAccept }`；运行 `pnpm run quality`。
2. **真浏览器 e2e 验收**：真实登录 → 渲染侧边栏真实点击进入 **「玩家 → 游戏用户」** → 输入 UID/账号查询并断言 `POST /api/gameUser/page` 请求体与表格渲染 → 断言正常/封禁行 `Tag` severity 类名不同 → 有 `gameUserEntity:update` 权限账号点击编辑弹窗，清空必填昵称点确定断言被拦截且弹窗保持、无写请求，合法修改提交断言回显与列表刷新 → 无 `gameUserEntity:update` 权限账号验证列表不渲染编辑按钮且直调 `/api/gameUser/update` 返回 403/拒绝 → 点击封禁断言弹出 `danger` 确认框含目标玩家标识，取消后行状态不变，确认后按钮 loading 防重并完成状态切换 → 切换 `.dark` 截 `shot()` 核验对比度。

---

### 示例 B：批量危险操作权限与范围确认（拆分为「平台全局配置」与「区服广播/运营批量下发」两类场景）

#### 已实现
- **权限控制的两层真实实现（以 `GameFrameX.Admin.Unified.Vue/src/views/platform/system/config/index.vue` 为例，严禁混为一谈）**：
  - **按钮层（DOM 隐藏）**：`GameFrameX.Admin.Unified.Vue/src/views/platform/system/config/index.vue` L16–17 对批量删除按钮同时使用 `v-if="state.selectlist.length > 0"`（选中数条件）和 `v-auth="'systemConfig:batchDelete'"` 指令；`v-auth`（`GameFrameX.Admin.Unified.Vue/src/directive/authDirective.ts` L26–48）在无权限时设置 **`el.style.display = 'none'`** 隐藏节点（SuperAdmin 短路返回 `true`）。
  - **多选列层（条件挂载）**：`GameFrameX.Admin.Unified.Vue/src/views/platform/system/config/index.vue` L47、L92 使用计算属性 `canBatchDelete = computed(() => auth('systemConfig:batchDelete'))` 配合 `v-if="canBatchDelete"`；`auth()`（`GameFrameX.Admin.Unified.Vue/src/utils/authFunction.ts` L17–20）返回布尔值决定 `<Column selectionMode="multiple">` 是否挂载到 DOM。
  - 搜索/重置/翻页时 `GameFrameX.Admin.Unified.Vue/src/views/platform/system/config/index.vue` L135/L147/L152/L198 已主动清空 `state.selectlist`；批删弹窗 L192 已传 `{ type: 'danger' }`。
- **批删权限的历史豁免与后端真实契约（平台全局配置）**：
  - `GameFrameX.Admin.Unified.Api/GameFrameX.Application/SeedData/System/GlobalMenuSeedData.Platform.cs`（L419–528）对 `route:systemConfig` 仅种入 `page/update/add/delete` 四个按钮（均 `SuperAdminOnly = true`），**并无 `systemConfig:batchDelete` 按钮种子**；该权限键目前登记于 `GameFrameX.Admin.Unified.Vue/scripts/permission-keys-ignored.json` L18 与 `GameFrameX.Admin.Unified.Vue/scripts/frontend-standards-allowlist.json` `permissions["systemConfig:batchDelete"]` 历史豁免中——**历史豁免仅放行静态门禁，不证明普通角色具备批删授权**。
  - 后端 `GameFrameX.Admin.Unified.Api/GameFrameX.Core/Service/Config/SystemConfigService.cs`（L16 `[PlatformScoped]`，登记于 `GameFrameX.Admin.Unified.Api/GameFrameX.Core.Tests/Architecture/PlatformScopedEndpoints.baseline.txt` L61）的 `BatchDeleteConfigAsync(List<long> ids)`（L153–173）**仅接收 ID 列表、返回 `Task`**（无逐条结果返回体；循环内遇不存在记录或 `SysFlag == YesNoEnum.Y` 会 `continue` 静默跳过，遇受保护配置码抛异常中断）。
- **运营邮件广播状态机、动作权限与受众四字段现状**：
  - **生命周期状态枚举（已实现）**：`GameFrameX.Admin.Unified.Api/GameFrameX.Entity/Game/Mail/MailCampaignPublishStatus.cs`（L18–33）与前端镜像 `GameFrameX.Admin.Unified.Vue/src/views/application/noticeCenter/mail/mailCampaignEntity/constants.ts`（L22–27）定义为 `Draft = 0`、`Published = 1`、`Revoked = 2`、`Failed = 3`。
  - **发布侧状态条件、编辑按钮三层差异与后端鉴权顺序（已实现 vs 存量差距）**：
    - `GameFrameX.Admin.Unified.Vue/src/views/application/noticeCenter/mail/mailCampaignEntity/index.vue` L109 定义 `canEdit(status)` 为 `Draft` 或 `Failed`，页面配置将其用于内置 `delete`（L171，另加 `row.isDelete !== true`）与 `customActions` 中的 `preview`（L180）、`publish`（L188），同时在 L170 声明了 `edit: { onClick: openEdit, visible: (row: any) => canEdit(row.publishStatus) }`；
    - **编辑按钮显隐三层区分（严禁将页面声明误作已生效限制）**：① 规格目标（`gfx-doc/dev/frontend-admin/spec.md` L319）期望 `edit`/`delete` 仅 `Draft`/`Failed` 可见；② 页面 `GameFrameX.Admin.Unified.Vue/src/views/application/noticeCenter/mail/mailCampaignEntity/index.vue` L170 声明了 `edit.visible`；③ **共享表格实际实现**（`GameFrameX.Admin.Unified.Vue/src/components/crud-data-table/index.vue` L169–172、L343–350 规范化为 `resolvedActions.edit`，但模板 **L99–107 内置编辑按钮仅检查 `v-if="resolvedActions.edit"` 与 `v-auth="`${authPrefix}:update`"`，并未调用 `resolvedActions.edit.visible(data)`**；仅 **L109 删除按钮**与 **L118 `customActions`** 才执行行级 `visible(data)`）。故静态代码下，具备 `mailCampaign:update` 时不可断言 `Published`/`Revoked` 行编辑按钮不可见，该差异登记为**存量差距**（不在 C417 改共享组件）；
    - **后端鉴权先于控制器与服务层状态守卫**：`GameFrameX.Admin.Unified.Api/GameFrameX.Web.Api/Startup.cs`（L332–333 `UseAuthentication()`/`UseAuthorization()` 先于 L362 `MapControllers()`）、`GameFrameX.Admin.Unified.Api/GameFrameX.Web.Api/Handlers/JwtHandler.cs`（L115–142、L148–154）、`GameFrameX.Admin.Unified.Api/GameFrameX.Web.Api/Handlers/PlatformJwtAuthenticationSetup.cs`（L73–83）与 `GameFrameX.Admin.Unified.Api/GameFrameX.Core/Service/Application/ApplicationAuthorizationService.cs`（L128–153）先校验应用访问权与动作权限（无应用访问权由 `WriteNotFoundAsync` 返回 HTTP `404` 按目标不存在；目标应用可访问但缺动作权限经 `OnForbidden` 返回 HTTP `403` / `AuthErrorCode.Unauthorized`）；**仅当应用访问权与对应动作权限均通过、且目标记录存在时**才进入 `GameFrameX.Admin.Unified.Api/GameFrameX.Application/NoticeCenter/GameMailCampaign/GameMailCampaignService.cs`：`PublishAsync`（L150–156）对非 `Draft`/`Failed` 抛 `MailCampaignErrorCode.AlreadyPublishedOrRevoked`（`31400001`，`GameFrameX.Admin.Unified.Api/GameFrameX.Core/Enum/Errors/MailCampaignErrorCode.cs` L12），`OnUpdatingAsync`（L84–95）独立校验记录存在且状态为 `Draft`/`Failed` 否则抛 `31400001`（服务端更新兜底，不据此推断越权写入）。
  - **撤回侧状态条件与权限键（已实现，与 `canEdit` 互斥）**：`GameFrameX.Admin.Unified.Vue/src/views/application/noticeCenter/mail/mailCampaignEntity/index.vue` L196 规定 `revoke` **仅在 `row.publishStatus === MailCampaignPublishStatus.Published` 时可见**；`detail`（L199–202）全状态可见；`Revoked` 行发布与撤回均不可见。后端 `GameMailCampaignService.cs` `RevokeAsync`（L220–226）仅放行 `Published`，否则抛 `MailCampaignErrorCode.StateOperationForbidden`（`31400005`，`MailCampaignErrorCode.cs` L36）。
  - **动作权限渲染与后端种子（已实现）**：本页 `authPrefix="mailCampaign"`（L21），`GameFrameX.Admin.Unified.Vue/src/components/crud-data-table/index.vue` 为内置编辑/删除渲染 `v-auth="`${authPrefix}:update`"`（L103）与 `:delete`（L111），为 `customActions` 渲染 `v-auth="`${authPrefix}:${action.auth}`"`（L116–121），即发布受 **`mailCampaign:publish`** 控制、撤回受 **`mailCampaign:revoke`** 控制（其余 `mailCampaign:preview`、`mailCampaign:detail`、`mailCampaign:update`、`mailCampaign:delete`）；权限键见 `GameFrameX.Admin.Unified.Vue/scripts/permission-keys.txt` L277–285，种子见 `GameFrameX.Admin.Unified.Api/GameFrameX.Application/SeedData/System/GlobalMenuSeedData.Content.cs`（`mailCampaign:preview` L839–864、`mailCampaign:publish` L867–892、`mailCampaign:revoke` L895–920，均为 `SuperAdminOnly = false`、`AllowAdminWhenSuperAdminOnly = false`，属普通管理员可见业务按钮）。
  - **受众四字段采集、预览/发布同源与弹窗确认**：`GameFrameX.Admin.Unified.Vue/src/views/application/noticeCenter/mail/mailCampaignEntity/component/EditDialog.vue`（L140–167 收集区服/渠道/最低/最高等级，L312–313 经 `parseIdsToArray` 序列化 `serverIdsJson`/`channelIdsJson`）；`GameFrameX.Admin.Unified.Api/GameFrameX.Application/ServerCenter/Mail/PublishMailCampaignRequest.cs`（L40–50）定义 `ServerIds`（空表示不限）、`ChannelIds`（空表示不限）、`MinLevel`（0 表示不限）、`MaxLevel`（0 表示不限）；`GameMailCampaignService.cs` 的 `BuildPreviewRequest`（L318–333，四字段 L326–329）与 `BuildPublishRequest`（L335–353，四字段 L346–349）同源传入该四字段。实体 `AreaId`（`GameFrameX.Admin.Unified.Api/GameFrameX.Entity/Business/Game/GameMailCampaignEntity.cs` L27）经 `ResolveAreaAsync`（L132/L158/L228 调用，实现于 L284–293）**仅解析目标游戏服管理地址 `GameAreaEntity.HttpManageUrl`**（用于调用 Server 预览/发布/撤回接口；当前分支 `GameFrameX.Admin.Unified.Api/GameFrameX.Entity/Business/Game/GameAreaEntity.cs` 未挂 `ApplicationId` 字段，`ResolveAreaAsync` 不解析应用归属）；目标应用归属与授权边界以 `gfx-doc/decisions/2026-12-12-application-access-isolation.md` 为准（多应用授权隔离态由当前授权应用上下文与后端应用授权校验确定，单游戏部署下即当前部署应用）。现状 `GameFrameX.Admin.Unified.Vue/src/views/application/noticeCenter/mail/mailCampaignEntity/component/PublishConfirmDialog.vue` 展示名称、邮件类型、发布状态、`serverCampaignId` 与预估命中数。发布弹窗通过 `CampaignScopeConfirmation.vue` 展示四字段受众条件并要求勾选确认；`GameFrameX.Admin.Unified.Vue/src/views/application/noticeCenter/mail/mailCampaignEntity/component/RevokeDialog.vue` 复用相同范围确认并展示不可逆提示；`GameFrameX.Admin.Unified.Vue/src/views/application/serverCenter/gameAreaMerge/index.vue` 已实现 Dry-Run 报告 + 双人复核 + 备份勾选确认。

#### 新增要求
将两类风险与作用域截然不同的批量/广播场景**分开规范**，并明确前端筛选与后端应用授权的职责边界：

1. **职责边界（后端授权 vs 前端筛选）**：
   - 前端 `ServerSelector` 与页内过滤条件**仅用于缩小视图与查询筛选**，不提供安全边界；
   - 平台级接口受 `[PlatformScoped]` / `SuperAdminOnly` 保护，业务级批量/广播接口在多应用隔离下由后端 `ApplicationAuthorizationService` 按 `X-Application-Id` 与应用成员角色直查库校验，越应用或撤权请求一律由服务端拒绝。
2. **场景 B1 · 平台全局配置批量删除（参考 `GameFrameX.Admin.Unified.Vue/src/views/platform/system/config/index.vue`）**：
   - **权限闭环前提**：若开放给非 SuperAdmin 角色，必须先在 `GlobalMenuSeedData.Platform.cs` 补齐 `systemConfig:batchDelete` 按钮种子并移出历史豁免清单，再显式授给目标角色；
   - **上下文批量栏（吸收 IBM Carbon 规范）**：选中 ≥1 行后，在表格顶部工具栏显现批量操作栏，显示「已选 N 项」、批删按钮（`severity="danger"`）与「清空选择」按钮；批量态弱化单行删除按钮；
   - **L3 平台全局范围确认弹窗**：`:dismissableMask="false"`，显式标注 **「平台全局配置（非单区服范围）」**、影响条数与前 3–5 条配置项名称/Code 摘要，明确提示内置系统参数（`SysFlag = Y`）将被跳过、受保护配置码会中止删除，并加二次强确认（勾选或输入条数）+ 确认键 `:loading`；
   - **真实响应 vs 未来逐条回执契约**：
     - **当前后端契约（返回 `Task`）**：前端不得虚构逐条成功/失败明细；请求完成后清空选集并全量重载列表，同时以提示说明「已提交批量删除，内置系统参数未删除项将在刷新后的列表中保留」；
     - **未来后端扩展逐条回执协议 / 验收模拟部分失败**：当批量接口返回 `{ succeededIds, failedItems: [{ id, reason }] }`（或验收阶段通过 Playwright 路由桩模拟部分失败响应）时，必须以结果面板或粘滞错误提示展示成功数、失败数与逐条失败原因（支持复制排查），并将已成功项移出选集。
3. **场景 B2 · 区服广播 / 运营批量下发（运营邮件广播发布与撤回，参考 `GameFrameX.Admin.Unified.Vue/src/views/application/noticeCenter/mail/mailCampaignEntity/index.vue`、未来批量封禁/发奖）**：
   - **L3 影响范围确认弹窗与预览摘要**：`:dismissableMask="false"`，使用 PrimeVue `<Message severity="warn|error" :closable="false">`（严禁 `bg-yellow-50`/`bg-orange-50` 亮色硬编码块），必须按预览与发布同源的四个受众字段（`ServerIds` / `ChannelIds` / `MinLevel` / `MaxLevel`，对应 `PublishMailCampaignRequest.cs` L40–50 与 `GameMailCampaignService.cs` `BuildPreviewRequest` L326–329、`BuildPublishRequest` L346–349）**逐项生成一致的受众条件摘要**（区服、渠道、等级各自写明「不限」或具体值），同步展示目标应用归属（多应用授权隔离态下由当前授权应用上下文与服务端应用归属确定并显式展示应用名/ID；单游戏部署态明示当前部署应用名与目标区服配置）、附件/奖励清单与预估命中人数（`Preview`）；**严禁仅凭 `ServerIds` 为空推断或提示全量玩家**。
   - **广播受众范围文案规则与边界对照（新增要求，静态预期；预览摘要与发布确认必须一致）**：
     - **反例（空区服 ≠ 全量）**：`ServerIds=[]`、`ChannelIds=[7]`、`MinLevel=20`、`MaxLevel=0` → 必须展示 **「不限区服；仅渠道 7；最低 20 级」**，**禁止出现「全量玩家」**；
     - **应用内全量判定**：仅当四个受众字段全部不限（`ServerIds=[]`、`ChannelIds=[]`、`MinLevel=0`、`MaxLevel=0`）**且目标应用已明确**（多应用授权隔离态下由当前授权应用上下文与服务端应用归属确定并显式展示应用名/ID；单游戏部署态明示当前部署应用名与目标区服配置）时，才提示 **「目标应用 X 内全量玩家」**；目标应用不明确时不得提示全量，必须先明确应用范围；
     - **边界对照表（四字段取值 → 预期摘要）**：

       | 用例 | `ServerIds` | `ChannelIds` | `MinLevel` | `MaxLevel` | 目标应用状态 | 预期受众摘要文案（预览与发布一致） |
       |---|---|---|---|---|---|---|
       | 反例：空区服 + 有限渠道与最低等级 | `[]` | `[7]` | `20` | `0` | 已明确（应用 X） | 目标应用 X：不限区服；仅渠道 7；最低 20 级（禁止出现「全量玩家」） |
       | 应用内全量：四字段全不限 + 应用明确 | `[]` | `[]` | `0` | `0` | 已明确（应用 X） | 目标应用 X 内全量玩家（不限区服；不限渠道；不限等级） |
       | 边界 1：四字段全不限 + 应用未明确 | `[]` | `[]` | `0` | `0` | 未明确 | 阻断确认，提示「请先明确目标应用范围」（禁止提示全量） |
       | 边界 2：指定区服白名单，其余不限 | `[3, 5]` | `[]` | `0` | `0` | 已明确（应用 X） | 目标应用 X：仅区服 3、5；不限渠道；不限等级 |
       | 边界 3：闭区间等级限制 | `[]` | `[]` | `20` | `50` | 已明确（应用 X） | 目标应用 X：不限区服；不限渠道；20–50 级 |
       | 边界 4：仅上限等级限制 | `[]` | `[]` | `0` | `30` | 已明确（应用 X） | 目标应用 X：不限区服；不限渠道；最高 30 级 |

   - **发布 / 撤回状态与动作权限正反例表（标明：以下为静态预期，未实发请求；逐行显式列明角色/应用访问权、具体动作权限键、对象存在性前提，禁止要求未授权请求返回业务状态码 `31400001`/`31400005`）**：

     | 行状态 | 角色、应用访问权与动作权限前提（逐权拆列） | 对象存在性前提 | 前端静态预期（已实现） | 后端直调静态预期（已实现） | 新增要求 / 存量差距 |
     |---|---|---|---|---|---|
     | `Published`（1） | 目标应用可访问；有 `mailCampaign:revoke`；无 `mailCampaign:update` / `publish` / `preview` / `delete` | 记录存在 | 撤回可见；发布/预览/删除因行级 `visible` 不可见；编辑因缺 `mailCampaign:update` 被 `v-auth` 隐藏 | 鉴权通过，允许撤回 | 新增要求：撤回弹窗须回显对象、填原因并做强确认 |
     | `Published`（1）（反例：双权） | 目标应用可访问；普通用户**同时有 `mailCampaign:update` 与 `mailCampaign:revoke`** | 记录存在 | 撤回可见，发布/预览/删除不可见；**编辑按钮因 `CrudDataTable` L99–107 未消费 `resolvedActions.edit.visible(data)` 而仅受 `resolvedActions.edit` 与 `v-auth="mailCampaign:update"` 制约，不可断言已发布行编辑按钮不可见** | 允许撤回；直调更新由 `GameMailCampaignService.cs` `OnUpdatingAsync`（L84–95）独立拦截抛 `31400001`（不据此推断越权写入） | **存量差距**（`spec.md` L319 期望隐藏、页面 L170 已声明 `edit.visible`、共享表格未消费，不在 C417 改代码） |
     | `Published`（1） | 目标应用可访问；无 `mailCampaign:revoke` | 记录存在 | 撤回按钮被 `v-auth="mailCampaign:revoke"` 隐藏，发布/预览/删除不可见 | 鉴权拒绝（`PlatformJwtAuthenticationSetup.cs` L73–83 `OnForbidden` HTTP `403` / `AuthErrorCode.Unauthorized`），不到达服务层、数据不变 | — |
     | `Draft`（0）/ `Failed`（3） | 目标应用可访问；同时有 `mailCampaign:publish` 与 `mailCampaign:preview` | 记录存在 | 发布与预览均可见，撤回不可见 | 鉴权通过，允许发布与预览 | 新增要求：发布确认弹窗须回显四字段受众摘要与强确认 |
     | `Draft`（0）/ `Failed`（3）（反例：仅有 publish 缺 preview） | 目标应用可访问；**仅有 `mailCampaign:publish`、缺少 `mailCampaign:preview`** | 记录存在 | 发布按钮可见；**预览按钮不会因发布授权而显示**（被 `v-auth="mailCampaign:preview"` 隐藏），撤回不可见 | 允许发布；直调 `POST /api/gameMailCampaign/preview` 被鉴权拒绝（HTTP `403` / `AuthErrorCode.Unauthorized`） | 三权独立（`preview`/`publish`/`revoke` 各自独立绑定，不因发布授权隐式开放预览） |
     | `Draft`（0）/ `Failed`（3） | 目标应用可访问；无 `mailCampaign:publish` | 记录存在 | 发布按钮被 `v-auth="mailCampaign:publish"` 隐藏，撤回不可见 | 直调 `POST /api/gameMailCampaign/publish` 被鉴权拒绝（HTTP `403` / `AuthErrorCode.Unauthorized`），不到达服务层、数据不变 | — |
     | 非法状态直调 · 分类 A（`Published`/`Revoked` 调 publish，或 `Draft`/`Failed`/`Revoked` 调 revoke） | **目标应用可访问、但缺对应动作权限**（如应用内仅只读成员，缺 `mailCampaign:publish` 或 `mailCampaign:revoke`） | 记录存在或不存在（鉴权先于查库） | 对应按钮不可见 | 鉴权先于控制器（`Startup.cs` L332–333 → L362，`ApplicationAuthorizationService.cs` L152 `ActionForbidden` / 单游戏 `JwtHandler.cs` L142），经 `OnForbidden` 返回 HTTP `403`（`AuthErrorCode.Unauthorized`），**不到达服务层，禁止要求返回 `31400001`/`31400005`** | — |
     | 非法状态直调 · 分类 B（`Published`/`Revoked` 调 publish，或 `Draft`/`Failed`/`Revoked` 调 revoke） | **无目标应用访问权**（多应用隔离态非应用成员、应用不存在/停用或缺有效 `X-Application-Id`） | 记录存在或不存在（鉴权先于查库） | 不可进入目标应用 | `ApplicationAuthorizationService.cs` L134–143 返回 `ApplicationNotFound` → `JwtHandler.cs` L127–130/L148–154 `WriteNotFoundAsync` 写出 HTTP `404`（按目标不存在处理，不泄露存在性，`OnForbidden` 检测 `Response.HasStarted` 不覆盖），**不到达服务层，禁止要求返回 `31400001`/`31400005`** | — |
     | 非法状态直调 · 分类 C1（`Published`/`Revoked` 调 publish） | **目标应用可访问 + 已授 `mailCampaign:publish`** | 目标记录存在（若不存在先在 L152 返回 `CommonErrorCode.RecordNotFound`） | 发布按钮不可见（`Revoked` 行发布与撤回均不可见） | 鉴权放行后进入 `GameMailCampaignService.cs` `PublishAsync`（L150–156）状态守卫，返回 `MailCampaignErrorCode.AlreadyPublishedOrRevoked`（`31400001`） | — |
     | 非法状态直调 · 分类 C2（`Draft`/`Failed`/`Revoked` 调 revoke） | **目标应用可访问 + 已授 `mailCampaign:revoke`** | 目标记录存在（若不存在先在 L222 返回 `CommonErrorCode.RecordNotFound`） | 撤回按钮不可见（`Revoked` 行发布与撤回均不可见） | 鉴权放行后进入 `GameMailCampaignService.cs` `RevokeAsync`（L220–226）状态守卫，返回 `MailCampaignErrorCode.StateOperationForbidden`（`31400005`） | — |
   - **强确认与操作留痕（新增要求）**：广播发布与不可逆撤回须要求回显操作对象、填写操作原因或勾选「已核对影响范围与附件」，确认键使用 `severity="danger"`（撤回等可用 `warn`）+ `:loading`。

#### 对应验收方法
1. **静态核查**：核验多选列用 `v-if="auth('...')"`、批量按钮带权限控制；核验 `mailCampaignEntity` 发布（Draft/Failed + `mailCampaign:publish`）与撤回（Published + `mailCampaign:revoke`）状态及权限键完全分离；核验 L3 确认弹窗含 `:dismissableMask="false"`、使用 `<Message severity="error|warn">` 而非 `bg-yellow-50`/`bg-orange-50`、确认按钮带 `:loading` 且受强确认门禁；核验搜索/重置/翻页/提交后均有清空选集逻辑。
2. **可执行、可断言的真浏览器与接口验收用例**：
   - **① 撤权拒绝断言**：先验证有权会话可见批量/发布/撤回入口；随后撤销目标账号对应权限（如 `systemConfig:batchDelete`、`mailCampaign:publish`、`mailCampaign:revoke` 或应用成员角色），断言：① 下一次交互或刷新后多选复选框列不挂载（`v-if` 为 `false`）、对应按钮不可见（`v-auth` 隐藏）且原页业务数据清除；② 使用该会话 Token 直接 `POST` 对应写接口（`/api/systemConfig/batchDelete`、`/api/gameMailCampaign/publish` 或 `/api/gameMailCampaign/revoke`）返回 HTTP `403` / 权限拒绝信封，数据库零变更。
   - **② 越范围拒绝断言**：构造越过边界的请求——场景 B1 在批删 ID 列表中夹带受保护配置 ID（如验证码/限流/日志/密码策略配置）断言服务端 `EnsureNotProtected` 拒绝；场景 B2 在多应用隔离下篡改 `X-Application-Id` 或在请求体注入无授权应用/越范围区服的目标 ID，断言后端按应用授权校验拒绝且不披露对象是否存在。
   - **③ 清选断言**：勾选 2 行后断言顶部批量栏显示「已选 2 项」与清空按钮 → 分别执行「搜索」「重置」「翻页」「提交成功」「提交失败刷新」五种路径，每条路径均断言选集长度归 `0`、表头全选框复位为未选、批量栏消失。
   - **④ 真实返回与模拟部分失败分轨断言**：对接真实 `SystemConfigService.BatchDeleteConfigAsync`（`Task`）时断言单次请求、确认键 loading、刷新后列表反映真实保留/删除状态；针对前端部分失败 UI 能力，另用 Playwright 路由桩**显式标注「模拟部分失败响应」**（1 成功 1 失败）验证成功数/失败数与逐条失败原因展示并 `shot()` 留证。
   - **⑤ 运营邮件发布/撤回/预览/编辑状态与权限分开验收断言**：按上表正反例逐项核对——① `Published` 行（无 `update` 有 `revoke` vs 同时有 `update` 与 `revoke` 存量差距对照，不把共享组件未消费 `edit.visible` 误作已隐藏；无 `revoke` 返回 403）、`Draft`/`Failed` 行（同时有 `publish`+`preview` vs 仅有 `publish` 缺 `preview` 预览按钮隐藏且直调 preview 返回 403 vs 无 `publish` 返回 403）与 `Revoked` 行（发布与撤回均不可见）；② 非法状态直调按三层前提分别断言（禁止要求未授权请求返回业务状态码 `31400001`/`31400005`）：目标应用可访问但缺动作权限 → 403（`AuthErrorCode.Unauthorized`）；无目标应用访问权 → 404（按目标不存在）；应用可访问 + 对应动作已授权 + 目标记录存在 + 状态不符 → `31400001`（publish）或 `31400005`（revoke），记录不存在先返回 `CommonErrorCode.RecordNotFound`。
   - **⑥ 运营邮件四字段广播范围与预览摘要一致性断言**：分别构造反例（`ServerIds=[]`、`ChannelIds=[7]`、`MinLevel=20`、`MaxLevel=0`）与全不限用例（`ServerIds=[]`、`ChannelIds=[]`、`MinLevel=0`、`MaxLevel=0`），断言：① 反例预览与发布弹窗均展示「不限区服；仅渠道 7；最低 20 级」且不出现「全量玩家」；② 四字段全不限且目标应用明确时展示「目标应用 X 内全量玩家」，应用未明确时阻断全量提示；③ 预览摘要与发布确认摘要逐项一致。

---

### 示例 C：加载 / 空态 / 异常态（参考 `GameFrameX.Admin.Unified.Vue/src/components/crud-data-table/index.vue`、`GameFrameX.Admin.Unified.Vue/src/views/application/dashboard/home/components/ServerHealthCard.vue`、`GameFrameX.Admin.Unified.Vue/src/utils/http/shared.ts`）

#### 已实现
- 局部刷新加载：`CrudDataTable` 配合 `v-block-loading="loading"` 实现表格区域遮罩（`z-index: var(--z-index-block)`，已适配 `.dark`），不阻塞顶栏与侧边栏导航；按钮写操作通过 `:loading` 展示局部加载。
- 摘要卡三态示范：`GameFrameX.Admin.Unified.Vue/src/views/application/dashboard/home/components/ServerHealthCard.vue`（L5–10）已显式拆分 `loadFailed`（`role="alert"`）、`loading || !loaded`（`role="status"`）、`servers.length === 0`（`role="status"`）与正常态，并保留刷新重试按钮；`GameFrameX.Admin.Unified.Vue/src/views/application/dashboard/home/components/BusinessOverview.vue`（L50）在未加载或失败时指标显示 `—` 而非 `0`。
- 全局接口错误拦截：`GameFrameX.Admin.Unified.Vue/src/utils/http/shared.ts` 已自动处理 `code === 401` 清 token 跳登录、业务错误码 `errors.codes.<code>` 5 语本地化 Toast。

#### 新增要求
- **首次加载 vs 局部刷新区分**：
  - 首次进入页面加载列表或卡片摘要时，优先用稳定高度骨架/加载占位（或带明确「加载中」状态文案的 `v-block-loading`），避免先闪现「暂无数据」再突变为表格行，禁止把未加载 KPI 渲染为 `0`；
  - 翻页、筛选、单行动作后的局部刷新仅在对应表格/区块显示 `v-block-loading` 或按钮 `:loading`，保留原筛选条件与当前视图滚动位置。
- **无数据 vs 筛选无结果明确区分**：
  - **初始无数据**：展示明确原因（「当前暂无记录」），对具备新增权限的页面提供直接「立即新建」行动邀请按钮；
  - **筛选无结果**（`queryParams` 含激活条件且返回 0 条）：展示「未找到符合筛选条件的记录」，并提供一键「重置筛选」按钮（避免误以为系统数据丢失）。
- **接口报错 / 403 无权限清晰兜底**：
  - 列表或汇总请求失败时，不得空 `catch` 静默留白或误展示「暂无数据」；卡片/表格区必须落入明确的错误态（`role="alert"` 展示失败提示 + 「重新加载」重试按钮），同时保留当前筛选条件；
  - 403 无权限响应或会话撤权时，展示明确的无权限态（或由路由守卫导向 401/403 页），并清空旧作用域缓存数据，不反复自动重试轰炸后端。

#### 对应验收方法
1. **静态核查**：检查请求 `catch` 分支是否维护独立 `loadFailed`/`errorMessage` 状态而非静默吞错；检查汇总指标初值在 `!loaded || loadFailed` 时输出 `—` 而非 `0`；检查空态/错误态文案全部走 5 语 i18n 且具 `role="status"`/`role="alert"`。
2. **真浏览器 e2e 验收（Playwright 路由拦截）**：
   - 延迟列表 API 800ms：断言期间展示 `v-block-loading`（或加载态）且不闪现空态，顶栏与侧栏仍可交互；
   - 正常空集合（无筛选）：断言显示「暂无数据」及（有权时）引导动作；
   - 带筛选条件返回空集合：断言显示「筛选无结果」与「重置筛选」按钮，点击后清空筛选并重新发查；
   - 拦截列表/汇总 API 返回 500 与 403：断言界面显示 `role="alert"` 错误态与重试按钮（500 点击重试成功恢复数据；403 清除旧数据不静默显示 0 或旧行），各态 `shot()` 留证。

---

### 示例 D：数字与 ID 对齐（参考 `GameFrameX.Admin.Unified.Vue/src/views/application/commerceCenter/webShop/index.vue`、`GameFrameX.Admin.Unified.Vue/src/views/application/commerceCenter/webShopOrder/index.vue`、`GameFrameX.Admin.Unified.Vue/src/components/crud-data-table/index.vue`、`GameFrameX.Admin.Unified.Vue/src/theme/primevue-overrides.scss`）

#### 已实现
- 全局工具类 `.tabular-nums`（`font-variant-numeric: tabular-nums`）与 `.font-mono` 已定义于 `GameFrameX.Admin.Unified.Vue/src/theme/primevue-overrides.scss`（L39–41、L69–71）。
- `CrudColumnConfig.numeric?: boolean` 已内置于 `GameFrameX.Admin.Unified.Vue/src/components/crud-data-table/index.vue`（L63–68）：当 `col.numeric === true` 时，同时向表头与单元格注入 `:headerStyle/:bodyStyle="{ textAlign: col.align ?? 'right' }"`，并**仅向数据单元格 `td` 注入 `:bodyClass="'tabular-nums'"`**。
- 内置主键首列 `showIdColumn`（L45–52）固定 `:headerStyle/:bodyStyle="{ textAlign: 'center' }"`。
- 已示范落地页面：`GameFrameX.Admin.Unified.Vue/src/views/application/commerceCenter/webShop/index.vue`（L95–99，`price`/`realPrice`/`weight`/`sales`）、`GameFrameX.Admin.Unified.Vue/src/views/application/commerceCenter/webShopOrder/index.vue`（L89–92，`orderId`/`gameShopId`/`roleId`/`areaId`）及 `GameFrameX.Admin.Unified.Vue/src/views/application/dashboard/home/` 全部 KPI 与时间读数。

#### 新增要求
全项目（本文件与 `gfx-doc/dev/frontend-admin/spec.md` 统一唯一口径）按以下 5 类语义执行：

| 数据类型 | `CrudColumnConfig` 配置 | 表头 `th` / 单元格 `td` 对齐 | 单元格 `td` 样式类 | 格式化规则与示例 |
|---|---|---|---|---|
| **金额 / 收入 / 价格** | `numeric: true`（必填） | 均为 **右对齐** | `.tabular-nums`（自动） | 明确币种/单位（表头或前缀），固定小数位 + 千分位，如 `¥1,280.00` 或 `128,000`（列头标「金额（分）」） |
| **数量 / 计数 / 在线人数 / 权重 / 排序号** | `numeric: true`（必填） | 均为 **右对齐** | `.tabular-nums`（自动） | 整数千分位（`toLocaleString()`），无数据显 `—`（不把空值显 `0`），如 `12,450` |
| **百分比 / 留存率 / 转化率** | `numeric: true`（必填） | 均为 **右对齐** | `.tabular-nums`（自动） | 统一保留 1–2 位小数 + `%`（同列精度一致），如 `42.80%` |
| **纯数字业务 ID（`roleId`/`accountId`/`areaId`/`gameShopId`/`templateId`/`serverCampaignId` 等）** | `numeric: true`（必填） | 均为 **右对齐**（内置 `showIdColumn` 主键首列维持 **居中**） | `.tabular-nums`（自动）；需要与字母混排或长雪花 ID 高辨识时可叠加 `.font-mono` | 严禁千分位逗号、严禁 `Number()` 截断雪花长 ID，如 `1894520192837` |
| **混合字符串编号（第三方订单号、PlanId、AccessKey）与绝对时间** | 混合编号可选 `align: 'left'`；时间列 `bodyKey` + `formatUnix` | 均为 **左对齐**（表头与单元格一致） | 混合编号用 `.font-mono`；时间列用 `.tabular-nums` | 混合编号原值透传如 `ORD-20261213-A9F2`；绝对时间固定 24 小时补零 `2026-12-13 09:05:08`，空值显 `—` |

- **手写子表与摘要卡同步适用**：非 `CrudDataTable` 场景（如 `GameFrameX.Admin.Unified.Vue/src/views/application/commerceCenter/gamePlayerOrder/index.vue` 内的渠道/状态统计子表 `DataTable`、首页 KPI 卡）必须显式为 `<Column>` 加 `:headerStyle/:bodyStyle="{ textAlign: 'right' }"` 及 `bodyClass="tabular-nums"`（不可写无效的 `:align`）。

#### 对应验收方法
1. **静态核查**：检查所有金额、数量、人数、百分比、权重、排序号与声明式纯数字业务 ID 列是否声明 `numeric: true`；检查混合编号是否套用 `.font-mono`、时间列是否套用 `.tabular-nums`；检查手写 `<Column>` 是否使用 `:headerStyle/:bodyStyle` 而非无效的 `:align`。
2. **真浏览器三层 DOM / 样式断言（表头 `th` + 表体 `tbody` + 数据单元格 `td`）**：
   - **表头层（`thead th`）**：对每个目标列，用 `getComputedStyle(th).textAlign` 断言数值与纯数字业务 ID 列为 `'right'`、内置 `showIdColumn` 列为 `'center'`、时间与混合字符串编号列为 `'left'`；
   - **表体层（`tbody`）**：断言 `tbody tr` 行数 > 0、每行 `td` 列数与 `thead th` 一致、无意外换行塌陷或横向溢出裁切；
   - **数据单元格层（`tbody td`）**：因 `crud-data-table/index.vue` L68 仅向 `td` 注入 `bodyClass="tabular-nums"`，逐行断言目标 `td`：① `getComputedStyle(td).textAlign` 与对应 `th` 完全一致；② `numeric: true` 列 `td.classList.contains('tabular-nums')` 为 `true` 且 `getComputedStyle(td).fontVariantNumeric.includes('tabular-nums')`；③ 等宽编号列 `td`（或其内层元素）含 `.font-mono` 且长 ID 文本与接口原始字符串逐字符相等（无科学计数法或末位精度丢失）；④ 截取亮/暗双主题表格 `shot()` 目检个位与小数点垂直对齐。
