---
version: "1.0"
name: GameFrameX Admin
description: GameFrameX Admin 全后台游戏运营控制台中文设计规范（基于 PrimeVue 4.5.5 Aura + PrimeFlex 4.0.0 + 品牌蓝 #03538F + 亮暗双主题）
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

> **一句话定位**：面向游戏运营、GM 与独立开发者的单壳高信噪比控制台设计规范。所有规则以当前仓库真实源码、PrimeVue Aura 语义令牌与 `gfx-doc/dev/frontend-admin/spec.md` 为真源，服务于人类开发与 AI 编码/验收闭环。

## 元信息、真源边界与参考来源

### 1) 真源优先级与维护边界

- **文档层级**：
  - 本文件（仓库根目录 `DESIGN.md`）是 **GameFrameX Admin 全控制台** 的视觉、布局、组件、交互与 AI 验收统一规范，由变更 `C417`（`gfx-doc/dev/frontend-admin/changes/C417-admin-design-md-governance/change.md`，Vault 实路径 `GameFrameX/Admin/gfx-doc/dev/frontend-admin/changes/C417-admin-design-md-governance/change.md`）登记维护。
  - `GameFrameX.Admin.Unified.Vue/DESIGN.md`（配套 `GameFrameX.Admin.Unified.Vue/PRODUCT.md`）为 **登录门面子契约**，仅规范 `src/views/login/` 的「纸面剧作卡」特化视觉装置（三张图纸插画、四角注册标记、盖章动效），在令牌、对比度与无障碍纪律上与本文件一致。
- **冲突裁决优先级（高 → 低）**：
  1. **源码实际实现与自动化门禁**：`GameFrameX.Admin.Unified.Vue/src/theme/*`、`src/main.ts`、`src/components/*`、`scripts/check-frontend-standards.mjs`、`eslint.config.mjs`。
  2. **工程规格与架构决策**：`AGENTS.md`、`gfx-doc/dev/frontend-admin/spec.md`、`gfx-doc/decisions/*`。
  3. **本文件 `DESIGN.md`**：全局 UI 设计、交互模式与验收检查项。
  4. **`GameFrameX.Admin.Unified.Vue/DESIGN.md`**：仅限登录门面页面的特化视觉细则。
- **维护责任与同步触发**：前端架构与设计负责人维护；每次变更品牌色板（`src/theme/brand.ts`）、图表色板（`src/theme/colors.ts`）、断点（`src/theme/breakpoints.scss`）、z-index（`src/theme/z-index.scss`）、全局样式覆写（`src/theme/primevue-overrides.scss`）、布局壳层（`src/layout/splitter/`）或共享组件契约（`SearchForm`/`CrudDataTable`/`BaseEditDialog`/`FormLabel`/`FieldHelp`/`AppConfirmDialog`/`ServerSelector`）时，必须在同一变更内同步本文件与 `gfx-doc/dev/frontend-admin/spec.md`。
- **适用范围（新建强制，存量渐进）**：
  - **强制遵循**：所有新建页面、新建弹窗/抽屉、新建共享组件，以及进行结构性改造的功能区块。
  - **存量渐进对齐**：不要求一次性批量重构存量历史页面；每次触碰存量页面修缺陷或增改字段时，顺手收敛触及区块内的硬编码色值、遗留 PrimeFlex 3 类、缺失 `numeric: true`、危险确认不足与 Tailwind 假类名。

### 2) 当前仓库技术栈真源快照

基于 `GameFrameX.Admin.Unified.Vue/package.json`、`src/main.ts` 与架构决策 `2026-10-20-primevue-version-lock.md` 核实：

| 维度 | 真实实现 | 硬约束 |
|---|---|---|
| 核心框架 | Vue `3.5.44` + Vite `6.4.4` + TypeScript `5.3.2` + Pinia `3.0.4` + Vue Router `5.4.0`（Hash 模式） | `<script setup lang="ts">`，组件 PascalCase multi-word |
| UI 组件库 | PrimeVue `4.5.5` + `@primevue/themes@4.5.4`（Aura 派生 `GameFrameXPreset`）+ `@primevue/forms@4.5.5` + `primelocale@2.6.0` | **Prime 系 7 包已精确锁定 MIT 终版，禁止升级 5.x，禁止引入 Element Plus 等第二组件库** |
| 布局工具类 | PrimeFlex `4.0.0`（`primeflex/primeflex.css`） | **未安装 Tailwind CSS**；PrimeFlex `.grid` 为 Flexbox，需 CSS Grid 时必须显式 `display: grid` |
| 图标体系 | FontAwesome Free `7.3.1`（主力业务与菜单）+ PrimeIcons `7.0.0`（仅限 PrimeVue 原生内部控件与 Confirm 图标） | 组件脚本内统一从 `src/utils/icons.ts` 导入具名图标 |
| 可视化与富编辑 | ECharts `6.1.0`（主图表）+ Chart.js `4.5.1`（PrimeVue Chart 可选 peer）+ Quill `2.0.3`（PrimeVue Editor 可选 peer）+ wangEditor `5.1.23` + Monaco `0.44.0` | 图表色统一取自 `src/theme/colors.ts`；复杂编辑控件窄屏挂载 `<NarrowScreenHint />` |
| 主题与国际化 | 品牌蓝 `#03538F` 11 阶色板 + `.dark` class 亮暗切换；vue-i18n `11.4.16` 5 语种（`zh-cn`/`en`/`zh-tw`/`ja`/`ko`） | 所有用户可见文案必须 5 语同步，严禁新增硬编码中文 |

### 3) 原始参考资料核对与原创转化边界

本规范核查以下 5 类原始公开规范并提炼转化为面向 GameFrameX Admin 游戏运营场景的原创规则；外部资料仅作为方法论输入，**不引入其外部组件库、字体资产或违背 PrimeVue Aura 的视觉套壳**：

| 参考类别 | 实查原始出处 URL | 吸收要点与在本文件中的落地章节 | 本项目维护边界 |
|---|---|---|---|
| Google `DESIGN.md` 格式规范 | [Google Labs 开源公告](https://blog.google/innovation-and-ai/models-and-research/google-labs/stitch-design-md/)、[google-labs-code/design.md](https://github.com/google-labs-code/design.md)、[docs/spec.md](https://github.com/google-labs-code/design.md/blob/main/docs/spec.md)、[Stitch Format Docs](https://stitch.withgoogle.com/docs/design-md/format) | YAML 令牌 + Markdown 设计理由双层结构、显式 Do/Don't、WCAG 对比度可检验；落地于头部 YAML Frontmatter、§2、§3、§14–§16 | 不强行引入 `@google/design.md` CLI 依赖；章节按 Admin 16 项业务诉求扩展 |
| `VoltAgent/awesome-design-md` | [VoltAgent/awesome-design-md](https://github.com/VoltAgent/awesome-design-md)、[vercel/DESIGN.md](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/vercel/DESIGN.md)、[linear.app/DESIGN.md](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/linear.app/DESIGN.md) | `AGENTS.md`（构建与工程流程）与 `DESIGN.md`（视觉与交互语言）双文件分工、可执行命名规则与具体组件参数；落地于元信息、§15、§16 | 仅采用文档组织范式，视觉值 100% 源自本仓源码，不套用外站色板 |
| Linear / Vercel 设计系统 | [Linear UI Redesign (Part II)](https://linear.app/now/how-we-redesigned-the-linear-ui)、[Linear: A calmer interface](https://linear.app/now/behind-the-latest-design-refresh)、[Vercel Geist Colors](https://vercel.com/geist/colors)、[Vercel Geist Typography](https://vercel.com/geist/typography) | 导航降噪让位于主内容区、发丝线单层结构（"Structure should be felt not seen" / "Draw each border once"）、半透明阴影、克制主色占比、亮暗表面层级与 Label/Copy/Tabular 字阶分离；落地于 §1–§5、§13 | 保留 GameFrameX 品牌蓝 `#03538F` 与制图纸工作台纸面语义，不改用纯黑白或紫蓝风格 |
| IBM Carbon Data Table | [carbon-website data-table/usage.mdx](https://github.com/carbon-design-system/carbon-website/blob/main/src/pages/components/data-table/usage.mdx)、[data-table/style.mdx](https://github.com/carbon-design-system/carbon-website/blob/main/src/pages/components/data-table/style.mdx) | 表格 5 部件解剖、表头与行高协调、行悬停扫读、三态排序提示、上下文批量操作栏（显已选数 + 退出取消 + 批量态防误触单行）、行内操作 ≤3 平铺否则收敛、长加载优先骨架屏/局部提示；落地于 §8 与示例 B/C | 严格对齐本仓 `CrudDataTable` 锁死的 `CrudColumnConfig` 契约，不引入 Carbon 组件 |
| Ant Design 中后台规范 | [Feedback](https://ant.design/docs/spec/feedback)、[Stay on the Page](https://ant.design/docs/spec/stay)、[Form Page](https://ant.design/docs/spec/research-form)、[Data Entry](https://ant.design/docs/spec/data-entry)、[Data Format](https://ant.design/docs/spec/data-format)、[Empty Status](https://ant.design/docs/spec/research-empty) | 提示/过程/结果三级反馈（重要失败不依赖短 Toast）、同页闭环与高危确认分层、表单分组阈值（`<7` / `7–15` / `>15`）与 Dialog/Drawer 分工、数字列右对齐与脱敏分级、空态原因+行动邀请；落地于 §7–§11 与示例 A–D | 按 PrimeVue 组件能力与本仓 `showConfirm`/`BaseEditDialog`/`FieldGroup` 落地，不引入 Ant Design |

---

## 1. 设计定位

### 1.1 产品与受众
- **产品形态**：GameFrameX Admin 是面向独立游戏开发者、小团队运营、GM 与客服的**游戏运营与联运控制台**（后端 `.NET 10 + SqlSugar` 三宿主 + 前端 `Vue 3 + PrimeVue` 单壳），不是通用 OA / CRM 或营销展示站。
- **信息架构边界**：
  - 单壳 9 根运营中心：总览（`dashboard`）、区服（`serverCenter`）、内容运营（`noticeCenter`）、在线运维（`gmCenter`）、玩家（`playerCenter`）、商业化（`commerceCenter`）、C 端交付（`clientDelivery`）、审计（`audit`）、系统（`system`）。
  - `全局配置` 仅 SuperAdmin 可见，普通管理员业务功能严禁落入全局配置。
  - **作用域定位**：当前交付版本以 `ServerId` 为唯一运营范围（顶栏 `ServerSelector` 全局切换，支持页内局部覆盖）；对演进中的多应用授权隔离能力（如 U15/C410–C415 决策 `2026-12-12-application-access-isolation.md`），应用/区服上下文切换器统一收敛在顶栏与标准页头槽位，不破坏既有单壳导航与页面骨架。

### 1.2 核心视觉气质
- **「纸面工作台」克制美学**：外壳（`src/layout/splitter/SplitterLayout.vue`、`SplitterMain.vue`）以制图纸色纸与 24px/120px 淡蓝格网为工作台底面，业务页面以高对比纸面卡片（`--p-content-background` + 1px 发丝线）浮于其上。
- **效率与可信优先**：
  - 导航、顶栏、分割线主动降噪，把视觉焦点留给数据表、状态异常与高风险确认信息；
  - 品牌蓝 `#03538F` 只承担主动作（Primary CTA）、当前焦点与主数据系列，不铺大面积高饱和彩底；
  - 动效极度克制，仅用于状态切换确认（如侧栏 250ms 折叠、按钮按压），拒绝纯装饰动画。
- **门面与后台的视觉边界**：登录页（`src/views/login/`）的三张 schematic 图纸插画、四角注册标记、滑块盖章压印属于 `GameFrameX.Admin.Unified.Vue/DESIGN.md` 定义的门面叙事装置；后台业务页只复用同一套 `--p-*` 令牌、发丝线、等宽数据与对比度纪律，不把图纸插画与盖章动画铺进普通业务页。

---

## 2. 品牌色彩

### 2.1 品牌主色十阶色板（唯一真源：`src/theme/brand.ts`）

品牌主色取自项目 Logo（`src/assets/logo-mini.svg`）深海蓝 `#03538F`，经 `@primeuix/themes` `palette('#03538F')` 固化为 11 档色阶，并在 `src/main.ts` 通过 `definePreset(Aura, { semantic: { primary: brandPrimaryPalette } })` 注入 `GameFrameXPreset`：

| 色阶 | 十六进制值 | PrimeVue 变量 | 典型用途 |
|---|---|---|---|
| `50` | `#f2f6f9` | `--p-primary-50` | 极淡选中底、浅色态提示底（**暗色下勿直接与 `surface-50` 混作背景**） |
| `100` | `#c3d6e4` | `--p-primary-100` | 文本选中态、柔和强调填充 |
| `200` | `#93b5cf` | `--p-primary-200` | 工作台格网线（38% 细格 / 62% 主格）、柔和描边 |
| `300` | `#6394ba` | `--p-primary-300` | 次级线稿、聚焦辅助描边 |
| `400` | `#3374a4` | `--p-primary-400` | 暗色模式自动提亮主色、工作台底纸混色基准 |
| `500` | `#03538f` | `--p-primary-500` / `--p-primary-color`（亮色） | **品牌主色**：主按钮、活跃导航、主折线系列、聚焦边框 |
| `600` | `#03477a` | `--p-primary-600` | 主按钮 Hover |
| `700` | `#023a64` | `--p-primary-700` | 主按钮 Active 按压 |
| `800` | `#022e4f` | `--p-primary-800` | 深墨强调 |
| `900` | `#012139` | `--p-primary-900` | 极深墨 |
| `950` | `#011524` | `--p-primary-950` | 暗部最深阶 |

- **单点修改原则**：后续如需调整品牌主色，只能修改 `src/theme/brand.ts` 一处，严禁在页面或组件中写死 `#03538f` 等品牌 hex。

### 2.2 中性表面与文本令牌（只认 PrimeVue 4 `--p-*`）

| 语义角色 | 权威 CSS 变量 | 使用规则 |
|---|---|---|
| 卡片/侧栏/顶栏纸面底 | `var(--p-content-background)` | 亮色 `#ffffff` / 暗色 `#18181b`，替代所有硬编码 `#fff` 与旧 `surface-card` |
| 发丝线边框/分割线 | `var(--p-content-border-color)` | 所有卡片、表格、顶栏、侧栏结构线统一使用 |
| 悬浮底色 | `var(--p-content-hover-background)` | 列表行、工具图标、下拉项悬停态 |
| 主文字/标题 | `var(--p-text-color)` | 正文、表头、Dialog Header（**禁止内联写死 `#fff`/`#000`**） |
| 次要文字/标签/辅助说明 | `var(--p-text-muted-color)` | 表单标签、空态、辅助说明 `FormHelpText`、时间戳副信息 |
| 工作台色纸底 | `color-mix(in srgb, var(--p-content-background) 90%, var(--p-primary-400))` | 定义于 `SplitterLayout.vue` `--desk-paper`，亮暗自动换墨 |

> **关键避坑**：PrimeVue 4 Aura preset **不存在** `--p-surface-ground`；严禁引用 Element Plus 或 PrimeVue 3 遗留变量（`--text-color-secondary`、`--surface-ground`、`--primary-color`、`--text-color`、`--red-500`）以及旧实用类（`surface-100`、`surface-card`、`surface-ground`、`text-color-secondary`）。

### 2.3 功能语义色与 PrimeVue `severity` 映射

- PrimeVue `Button` / `Tag` / `Message` 的合法 `severity` 为：`primary`（默认）、`secondary`、`info`、`success`、`warn`、`danger`、`contrast`。
- **强规则**：警示态必须写 **`warn`**，严禁写 **`warning`**（PrimeVue 4.5 会静默回退默认主色蓝，且 `pnpm run check:frontend` 的 `primevue-severity` 会直接拦截；仅 `src/utils/message.ts` 自有抽象 `MessageType` / `showConfirm` 保留 `'warning'` 映射）。
- 运营状态语义统一约定：

| 业务语义 | `Tag` / `Message` `severity` | 典型游戏运营状态 |
|---|---|---|
| 正常 / 成功 / 在线 / 生效 | `success` | 区服在线、订单已发货、邮件已发布、处罚已解除/申诉通过、账号正常 |
| 提示 / 信息 / 进行中 / 草稿 | `info` | 草稿、排队中、审批中、只读说明、普通道具标签 |
| 警示 / 待处理 / 维护 / 沙箱 / 撤回 | `warn` | 区服维护、待审举报、沙箱测试订单、已撤回活动、即将过期凭证 |
| 危险 / 失败 / 封禁 / 异常 / 阻断 | `danger` | 账号封禁、发货失败、停服/宕机、不可逆删除与强确认提示 |
| 归档 / 停用 / 历史 / 中性 | `secondary` | 已合服/已归档、禁用开关、无数据占位 |

- **Canvas 图表色隔离**：ECharts 等 Canvas 场景无法读取 CSS 变量，统一从 `src/theme/colors.ts` 导入（`BRAND_BLUE`、`CHART_SERIES_COLORS`、`CHART_AXIS_COLORS`、`DECORATIVE_GRADIENTS`、`CATEGORY_ICON_COLORS`）；样式层（`.scss` / `<style>`）禁止反向依赖 `colors.ts`。

---

## 3. 字体排版

### 3.1 字体栈（真源：`src/theme/primevue-overrides.scss`）
- **正文字体栈**：`-apple-system, BlinkMacSystemFont, 'Segoe UI', 'PingFang SC', 'Hiragino Sans GB', 'Microsoft YaHei', sans-serif`（`body` 默认 `14px`、`line-height: 1.5`）。不额外引入第三方 Web Font，避免加载闪烁与离线部署依赖。
- **等宽字体公共类 `.font-mono`**：`ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, "Liberation Mono", "Courier New", monospace !important`。
  - **必用场景**：AccessKey/Secret、JSON 配置/策略载荷、SQL/Diff 内容、动态作业 C# 脚本、雪花长 ID、第三方订单号/交易哈希、Webhook 回调 URL。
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
- **等宽数字（Tabular Figures）**：所有表格数字列、时间戳、金额、百分比、进度计数、KPI 读数必须启用 `font-variant-numeric: tabular-nums`（全局工具类 `.tabular-nums`，`CrudDataTable` 声明 `numeric: true` 时自动添加），避免纵向扫读或动态刷新时数字左右跳动。
- **弱化不降透明度**：次要说明必须使用完整 `var(--p-text-muted-color)` 配 `12px` 字号，禁止对文字叠加 `opacity` 或透明 `color-mix` 压低对比度。

---

## 4. 间距布局

### 4.1 全局外壳尺寸与结构（真源：`src/layout/splitter/`）
- **左侧导航栏（`SplitterLayout.vue` / `SplitterAside.vue`）**：桌面展开宽 `220px`，折叠宽 `64px`（与 `VerticalMenu.vue` `.menu-collapsed` 强绑定，修改必须同步）；右侧 `1px solid var(--p-content-border-color)` 发丝线。`<1024px` 视口切换为左侧 `MobileMenuDrawer`（宽 `260px`），不占主区宽度。
- **顶栏（`SplitterHeader.vue` + `topBar/index.vue`）**：固定高 `50px`，左右内距 `16px`，底部 1px 发丝线；左侧为 `44×44px` 折叠按钮 + 面包屑；右侧为全局 `ServerSelector`（非超管显示，桌面 Select 宽 `180px` / 手机 `130px`）+ `UserDropdown`。
- **标签栏与主滚动区（`SplitterMain.vue`）**：顶部 `TagsView` 标签栏（`z-index: $z-index-sticky`），中间 `.desk-scroll` 工作台滚动容器内距 `16px`，底部 `Footer`。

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
- **分组分隔**：表单弹窗内优先使用 `FieldGroup.vue`（`Divider` 或 `Fieldset`），保持与 `BaseEditDialog` CSS 变量 `--bed-columns`/`--bed-gap` 一致。

### 5.3 阴影与 Z-Index 分层
- **阴影极简**：常态页面卡片、表格、工具栏使用「纸面背景 + 1px 发丝线」，**不添加常规投影**；阴影只留给明确脱离文档流的浮层（`Dialog`、`Drawer`、`Popover`、`Toast`、下拉面板），且必须保持柔和半透明单层，禁止硬 offset 投影、霓虹发光或用阴影抬升替代常规按钮 hover。
- **Z-Index 6 档刻度（真源：`src/theme/z-index.scss`）**：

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
- **主力图标库**：FontAwesome Free `7.3.1`（`src/utils/fontawesome.ts` 已全局注册 `fas`/`far`/`fab` 与 webfont）。
  - 在 `<script setup>` / 组件 props 传组件对象时，**统一从 `src/utils/icons.ts` 导入具名图标**（如 `faUsers`、`faServer`、`faTrash`），禁止直接零散从 `@fortawesome/free-solid-svg-icons` 导入。
  - 在模板类名或 `CrudAction.icon` 配置字符串时，使用标准 `fa-solid fa-*` 类名。
- **PrimeIcons（`pi pi-*`）边界**：仅用于 PrimeVue 原生组件内部默认图标与 `AppConfirmDialog` / `showConfirm`（如 `pi-exclamation-triangle`、`pi-trash`），业务表格与工具栏按钮禁止混用 `pi-*` 与 `fa-*`。

### 6.2 游戏运营高频动作标准图标映射

严禁「动词与图标语义错配」（例如停服误用播放键、封禁/开服误用编辑笔）：

| 动作语义 | 标准图标类名 | `src/utils/icons.ts` 符号 | 建议按钮风格 |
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

### 7.1 按钮层次与防连点
- **主动作唯一性**：单个表单、弹窗底部或卡片操作栏最多保留 1 个实心 Primary 按钮；其余动作降级为 `outlined`、`secondary`、`text` 或 `link`。
- **弹窗底栏顺序**：右对齐，`取消`（`text` 或 `secondary`）在左，主确认/危险确认按钮在右。
- **异步防重**：所有触发网络写入的按钮在请求期间必须绑定 `:loading`（`BaseEditDialog` 已内置 `submitting` 守卫，`showConfirm` 通过 `onAccept` 内置确认键 loading）。

### 7.2 反馈组件分级（真源：`src/utils/message.ts`、`src/utils/http/shared.ts`）

| 级别 | 承载组件 / API | 时长与打断策略 | 适用场景 |
|---|---|---|---|
| L1 轻量瞬时结果 | `Toast`（`showSuccess` 3000ms / `showMessage` info 3500ms / `showWarning` 4500ms / `showError` 6000ms） | 非阻塞自动消失（右上角，窄屏 `max-width: calc(100vw - 40px)`） | 保存/删除成功、复制成功、常规校验失败、一般接口异常 |
| L2 重要/长文本失败 | `showError(msg, true)`（sticky 粘滞）或 `<Message severity="error">` / 结果弹窗 | 不自动消失，须手动关闭或停留在页内 | 批量操作部分失败汇总、需要复制排查的错误详情、网络断开无法加载主数据 |
| L3 页内/弹窗常驻提醒 | PrimeVue `<Message severity="info\|warn\|error\|success" :closable="false">` | 静态嵌入内容流，亮暗自动适配 | 不可逆操作前警告、权限范围说明、合服 Dry-Run 影响摘要 |
| L4 阻塞式确认 | `showConfirm(msg, title, { type: 'danger', onAccept })` 或独立确认 `Dialog` | 模态阻断，显式确认/取消 | 单行删除、封禁/停服、邮件发布/撤回、批量危险操作 |

- **拦截器去重原则**：HTTP 业务失败（`code !== 0`）与 HTTP ≥ 400 错误已由 `src/utils/http/shared.ts` 统一查 `errors.codes.<code>` 本地化并弹出 Toast，业务调用方禁止再重复 `showError`。

### 7.3 表单输入与辅助控件
- **Select 搜索必开**：非极简二元下拉的生产 `<Select>` 一律带 `filter` prop（**禁止写无效的 `filterable`**）；编辑态禁用 `<Select>` 必须在历史值缺失于当前候选项时注入兜底 option，禁止显示 placeholder 空白。
- **密码输入**：统一使用 `<Password :feedback="false" toggleMask class="w-full">`，禁止裸 `<InputText type="password">`。
- **字段说明**：优先使用 `FieldHelp`（`src/components/form-help-text/FieldHelp.vue`，内置展开按钮、多行折行、类型推断说明与 `aria-describedby`）或轻量内联 `FormHelpText`（`src/components/form-help-text/index.vue`）。
- **单选 / 多选 / 开关选型**：≤4 个互斥固定选项优先 `RadioButton`/`SelectButton`，≥5 项或动态数据走 `Select filter`；表单内随提交生效的布尔配置使用 `ToggleSwitch`（新增态 `IsEnabled` 默认 `false`），列表中即时生效开关必须配防抖或确认提示。

### 7.4 自定义控件交互反馈与触控目标
- 自定义可点击元素（顶栏工具按钮、TagsView 标签、通知条目等）必须实现 `:active` 双通道反馈：背景加深 + `transform: scale(0.92~0.96)`（保证 `prefers-reduced-motion` 关闭缩放后仍有清晰视觉响应）。
- 小图标按钮最小可点热区 `36×36px`（如 `CrudDataTable` `bp-down(sm)` 行内操作按钮、TagsView 关闭/刷新按钮），顶栏折叠按钮 `44×44px`。

---

## 8. 表格数据

### 8.1 标准数据表契约（真源：`src/components/crud-data-table/`）
- 普通列表页统一采用 `CrudDataTable` + `useCrudTable` + 声明式 `:columns="CrudColumnConfig[]"`（树形列表如 `system/menu` 必须使用 PrimeVue `TreeTable`）。
- `CrudColumnConfig` 锁定字段集：`field`、`header`、`width?`、`align?`、`numeric?`、`frozen?`、`sortable?`、`sensitive?`、`bodyKey?`、`responsivePriority?`（不可私自扩字段）。
- 默认开启 `showGridlines stripedRows scrollable`，保持表头与数据行密度统一、行悬停清晰，避免嵌套表格。

### 8.2 列宽、对齐与溢出
- **对齐铁律**：
  - 文本/名称/账号/描述/原因：左对齐；
  - 金额、数量、次数、百分比、在线人数、权重/排序号等可比数字：**必须设置 `numeric: true`**（自动注入 `.tabular-nums` 且默认右对齐）；
  - UID / 角色 ID / 订单号 / 雪花长 ID：启用 `.tabular-nums` 或 `.font-mono`，长 ID 字符串原值透传，禁止 `Number()` 截断；
  - 时间戳：统一通过 `formatUnix()` 输出 `YYYY-MM-DD HH:MM:SS` 并配 `.tabular-nums`；
  - 状态 `Tag` / 布尔标识：左对齐或居中（同表统一）。
- **PrimeVue 4.5 对齐实现约束**：PrimeVue `Column` 不存在 `align`/`alignHeader` prop，声明式 `CrudColumnConfig` 已自动映射至 `:headerStyle/:bodyStyle="{ textAlign }"`；手写 `DataTable` 时必须同样用 `headerStyle`/`bodyStyle`。
- **长文本溢出**：描述、JSON、失败原因等长字段须设合理列宽并控制换行或省略（配详情弹窗/Tooltip 查看全文），禁止把整表横向撑爆。

### 8.3 工具栏、排序、批量操作栏与行内操作
- **表头工具栏**：右侧默认提供列显隐与顺序配置 `ColumnConfigPanel`（偏好键 `crud-table:columns:${authPrefix}`）和按需导出的 Excel 按钮（`showExport` + `${authPrefix}:export`，自动排除 `sensitive: true` 列）；左侧 `#toolbar-left` 承载业务上下文动作或批量操作条。
- **排序**：可排序列显式标 `sortable: true`，三态清晰（未排序 / 升序 / 降序），分页请求体同步透传排序字段与方向。
- **上下文批量操作栏（新增规范）**：
  - 支持多选的表格（`#extra-columns` 放 `selectionMode="multiple"`），复选框列显隐必须受对应批量权限控制；
  - 选中 ≥1 行时，在表格顶部工具栏区域显现清晰的上下文批量栏：展示**已选条数**、受权限控制的批量按钮（危险类标 `danger`）与**清空选择**按钮；
  - 翻页、重新查询、重置筛选、批量提交完成后，**必须清空已选数组**，防止跨页残留旧选中项；
  - 批量选择激活时，建议弱化或禁用单行破坏性按钮，避免运营人员混淆「当前行」与「已选 N 行」。
- **行内操作列**：固定右侧（`frozen alignFrozen="right"`），受 `hasAnyAuth(...)` 控制整体显隐；常规操作 ≤3 项直接平铺（详情/编辑/删除），操作数超过 3 项时优先将低频动作收纳到详情/处置抽屉或溢出菜单，防止操作列宽度失控（参考 `actionColumnWidth` 尽量控制在 `140px–260px`）。

### 8.4 加载态、空态、敏感列与分页
- 加载态：表格使用 `v-block-loading="loading"` 局部遮罩（不锁死顶栏/导航），禁止列表空白闪烁。
- 空态：必须区分「无数据」与「按筛选条件无结果（提示清除筛选）」，以及「接口异常（提示重试）」（见下方示例 C）。
- 敏感列：手机号、余额、密钥、Token 等必须标记 `sensitive: true`，保证既不在列配置面板可被误暴露、也不会随 Excel 导出泄露。
- 分页：置于表格正下方居中，`totalRecords` 驱动总页数，`pageCount <= 1` 自动隐藏分页器；`rowsPerPageOptions` 不超过 `MAX_PAGE_SIZE`。

---

## 9. 表单弹窗

### 9.1 载体选型：Dialog vs Drawer vs 独立页

| 载体 | 适用场景 | 宽度与交互契约 | 仓库典型示例 |
|---|---|---|---|
| `BaseEditDialog`（模态 `Dialog`） | 标准 CRUD 新增/编辑（≤15 字段或分组可控） | 默认宽 `min(720px, calc(100vw - 32px))`；内置 `useEditDialog` + `submitting` 防重 + `useRequiredFields`；**views 禁止直接调 `useEditDialog`** | `playerCenter/gameUserEntity/component/EditDialog.vue`、`serverCenter/gameAreaEntity/component/EditDialog.vue` |
| 轻量独立 `Dialog` | 高危二次确认、单动作带理由表单（封禁/撤回/重试/吊销）、一次性 Secret 展示 | 宽度必用 `min(Npx, calc(100vw - 32px))`；高危确认须设 `:dismissableMask="false"` 防误点遮罩关闭 | `mailCampaignEntity/component/PublishConfirmDialog.vue`、`RevokeDialog.vue`、`gameAppOpenAccess/component/SecretDialog.vue` |
| 右侧 `Drawer` | 只读长详情/Diff 对比、需对照主列表的边查边处置面板、文件预览、集群状态 | 右侧滑出，桌面对宽 `40vw–60vw`（窄屏自适应全宽），不打断原列表筛选上下文 | `audit/logDiff/component/DetailDrawer.vue`、`gmCenter/reportCase/component/HandleDrawer.vue`、`gameMailEntity/component/InfoDrawer.vue` |
| 独立页面 / 向导页 | 多步骤极高危流程（创建→Dry-Run→双人复核→执行）、大型系统配置单页 | 独立路由菜单或明确步骤状态机，提供刷新恢复与执行报告留痕 | `serverCenter/gameAreaMerge/index.vue`、`serverCenter/gameAreaProvision/index.vue`、`system/platformLoggingConfig/index.vue` |

### 9.2 表单分组与必填校验规则
- **分组阈值**：
  - `< 7` 个字段：单列顺序排布，不强加分组线；
  - `7–15` 个字段：使用 `BaseEditDialog` 配套组件 `FieldGroup.vue`（`variant="divider"` 或 `fieldset`）按业务域分组，共用 `--bed-columns` / `--bed-gap` 对齐标签列；
  - `> 15` 个字段或包含多个大段 JSON/多语言数组：必须分 `FieldGroup` 且开启 `scrollable`，必要时按业务模块拆 Tab 或改独立页面。
- **必填星号唯一来源**：所有必填字段的 `*` 统一由 `FormLabel` + `useRequiredFields(props.rules)`（或显式 `required` prop）渲染，禁止在 i18n 文案里手拼 `*`。
- **字段壳与错误展示**：优先复用 `src/components/crud-form-fields/`（`TextField`、`TextareaField`、`SelectField`）；校验失败在字段正下方以 `<Message v-if="invalid" severity="error" size="small" variant="simple">` 持久提示，直至用户修正。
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
- **结构**：顶部 `Card`（`SearchForm`） + `8px` 间距 + 主 `Card`（`CrudDataTable` 声明式 `:columns` + `v-block-loading` + 分页） + `BaseEditDialog`。
- **关键契约**：`authPrefix` 贯通搜索新增、导出、行内操作；编辑权限固定 `${authPrefix}:update`；删除走 `useCrudTable.onDelete`（自带行名拼接与 `danger` + `onAccept` 防连点）。
- **参考源码**：`src/views/commerceCenter/webShop/index.vue`、`src/views/clientDelivery/gameAppOpenAccess/index.vue`。

### 模板 2：指标汇总 + 明细列表页
- **结构**：顶部 `SearchForm` 卡 + 指标汇总卡（显式 `display: grid` + 响应式 `.grid-cols-4`/`.grid-cols-2` + `.tabular-nums` + 独立加载与失败占位 `—`） + 明细 `CrudDataTable` 卡。
- **关键契约**：汇总请求与列表查询共享过滤条件，刷新时同步更新；汇总失败不得静默显示 `0` 误导为无流水，须显示 `—` 与可重试错误提示。
- **参考源码**：`src/views/dashboard/home/index.vue`（概览卡基准）、`src/views/commerceCenter/gameOrderEntity/index.vue`（汇总+明细结构，存量待按本规范补齐显式 grid、加载/错误态与 `numeric: true`）。

### 模板 3：高风险运营账本与处置页
- **结构**：`SearchForm` + `CrudDataTable`（状态机门禁 `visible` 函数严格限定每行可执行动作） + 只读 `DetailDialog`/`Drawer` + 独立危险动作 `ActionDialog`（含影响对象回显、不可逆提示、操作原因必填与防连点）。
- **参考源码**：`src/views/noticeCenter/mail/mailCampaignEntity/`、`src/views/playerCenter/gamePenaltyEntity/`、`src/views/gmCenter/reportCase/`。

### 模板 4：多步骤高危运维向导页
- **结构**：页头说明与主操作按钮 + 计划列表 + 状态驱动向导弹窗/面板（创建计划 → Dry-Run 影响明细表 → 审批人/复核人双人分离 → 备份标识与显式勾选确认 → 执行与失败可恢复重试）。
- **参考源码**：`src/views/serverCenter/gameAreaMerge/index.vue`、`src/views/serverCenter/gameAreaProvision/index.vue`。

### 模板 5：受控配置页与树形结构页
- **受控配置页**：按功能分组展示受控表单（禁裸 JSON 替代受控字段），敏感凭据掩码展示「已配置 N 条」且留空不覆盖原值，保存按钮受 `v-auth` 控制（参考：`src/views/system/platformLoggingConfig/index.vue`、`platformPasswordPolicyConfig/index.vue`）。
- **树形列表页**：后端返回嵌套 `children` 时使用 PrimeVue `TreeTable`（禁止强塞 `CrudDataTable`），默认展开可折叠，插槽读 `node.data`，时间列用 `formatUnix`（参考：`src/views/system/menu/index.vue`）。

---

## 11. 游戏运营交互

### 11.1 作用域与并发请求隔离
- **区服作用域**：顶栏 `ServerSelector`（`useServerStore`）为全局唯一区服上下文；支持页内覆盖的页面显式传 `mode="local"` 并清楚标识当前生效区服。
- **防过期响应覆写**：切换区服/筛选条件或后续演进切换应用时，必须记录请求版本/序号，晚到的旧作用域响应直接丢弃，严禁覆写新页面数据。
- **撤权与空作用域**：当无可用区服（或后续多应用隔离下无授权应用/会话被撤权）时，立即清除旧页面数据与详情抽屉，展示明确空态/无权限状态，不保留上一作用域残留值。

### 11.2 权限闭环规则
- **三层一致**：后端动态菜单树控制可见导航 + 前端 `v-auth` / `auth()` / `hasAnyAuth()` 控制按钮与批量复选框列 + 后端端点最终鉴权。
- **严禁未注册指令与错误后缀**：仅使用已注册的 `v-auth`（支持单串或数组任一命中），禁用 `v-auths`/`v-auth-all`；编辑动作权限码后缀固定 `:update`，不可造 `:edit`；新增权限码必须同步后端菜单种子并通过 `pnpm run check:permissions`。

### 11.3 危险操作四级确认矩阵

| 风险等级 | 典型游戏运营操作 | 强制交互要求 |
|---|---|---|
| **L1 低危可逆** | 保存草稿、切换筛选项、刷新统计、导出只读报表 | 直接执行或轻量确认 + Toast 反馈 |
| **L2 常规破坏/单目标写操作** | 删除单条配置、单玩家封禁/解封、单区服停服/重启、单笔订单补发 | `showConfirm(msg, title, { type: 'danger', onAccept })`；**文案必须带出目标实体标识**（玩家 UID/账号、区服名+ID、订单号+金额），确认键 `danger` 且异步 loading 防连点 |
| **L3 广播/批量/不可逆操作** | 批量删除、批量封禁/发奖、运营邮件发布/撤回、机器凭证吊销 | 专用确认 `Dialog`（`:dismissableMask="false"`）：展示**影响范围摘要**（区服/全服标识、目标数量或预估命中数、代表性对象或附件清单）+ `<Message severity="warn\|error">` 不可逆说明 + 操作原因必填或强确认勾选/输入确认词 + `:loading` 防连点 + 结束后展示执行汇总与失败明细 |
| **L4 生产级极高危基础设施** | 合服、清档、核心数据迁移 | 独立多步向导：Dry-Run 影响报告 + 申请与复核双人分离（禁止同人自批）+ 备份标识与显式勾选确认 + 执行状态轮询与审计留痕 |

### 11.4 资金、道具与密钥安全交互
- **奖励/道具载荷**：所有 `itemsJson` / `attachmentsJson` / `rewardItemsJson` 必须经 `src/components/reward-items-editor/rewardItems.ts` 归一化与序列化（读取转 camelCase，落库维持跨端 PascalCase），雪花 ID / ItemId 字符串原值透传，禁止 `Number()` 转换。
- **金额与单位**：金额列和确认弹窗必须明确单位（分/元）及币种，必要时同时标注格式化数值，防止「100 分误看成 100 元」导致错发或误赔。
- **一次性密钥**：机器凭证 `AccessSecret` 等密钥仅在签发/轮换响应时经独立 `SecretDialog` 一次性明文展示（提供一键复制与「关闭后不可再查」警示）；列表、详情与导出中永久禁止输出明文。
- **时间精确性**：运营审计、订单支付、活动生效、封禁到期等业务时间一律显示 24 小时制绝对时间（`YYYY-MM-DD HH:MM:SS`），不得仅用「刚刚/2 小时前」模糊展示。

---

## 12. 可视化

- **技术选型**：图表统一使用 ECharts `6.1.0`（复杂统计/趋势/分布）或 PrimeVue `Chart`（基于 `chart.js@4.5.1` 的轻量图）；禁止引入 AntV / ApexCharts / Highcharts 等额外图表库。
- **配色规范**：必须从 `src/theme/colors.ts` 读取色板——第一数据系列固定为 `BRAND_BLUE`（`#03538f`，即 `CHART_SERIES_COLORS[0]`），多系列按 `CHART_SERIES_COLORS` 顺序取色；坐标轴文字与网格线按 `themeConfig.isIsDark` 切换 `CHART_AXIS_COLORS.light` / `CHART_AXIS_COLORS.dark`。
- **生命周期与暗色重绘**（参照 `src/views/dashboard/home/components/HomeTrendChart.vue`）：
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
- `src/main.ts` 配置 `darkModeSelector: '.dark'`；`themeConfig.isIsDark` 持久化于 Pinia store，由 `App.vue` 挂载与顶栏 `UserDropdown.vue` 切换时同步 `document.documentElement.classList.toggle('dark')`。
- 品牌色板 `brandPrimaryPalette` 在亮暗两态共用，暗色下 Aura 语义层自动将主色提亮至 `400` 档（`#3374a4`）以保障暗底可读性。

### 13.2 暗色表面与对比度规则
- **全部走语义令牌**：背景用 `var(--p-content-background)`、边框用 `var(--p-content-border-color)`、悬浮用 `var(--p-content-hover-background)`、文字用 `var(--p-text-color)` / `var(--p-text-muted-color)`。
- **混色基准防反白（关键实踩坑）**：派生底纸/强调底必须以会随主题翻转的 `var(--p-content-background)` 为基底（例如 `SplitterLayout.vue` 的 `color-mix(in srgb, var(--p-content-background) 90%, var(--p-primary-400))`），禁止把 `var(--p-surface-50)` 与不翻转的 `var(--p-primary-50)` 直接混色当暗色底面。
- **禁止亮色硬编码块**：严禁在业务组件中使用 `bg-yellow-50`、`bg-orange-50`、`bg-white`、`#ffffff`、`color: #fff`（Dialog `#header` 历史白字隐身坑）或 PrimeFlex 3 遗留类 `surface-100`/`surface-ground`/`text-color-secondary`；警告/信息块统一改用 PrimeVue `<Message severity="warn|info|error">`。
- **对比度与双主题验收**：暗色模式下正文文字对比度 ≥ `4.5:1`，大字（≥18px 常规或 ≥14px 加粗）与交互图标 ≥ `3:1`；ECharts 与自定义 SVG 须同步响应暗色切换。

---

## 14. 响应式与无障碍

### 14.1 响应式三档断点体系（真源：`src/theme/breakpoints.scss`）

| 断点名 | CSS 变量 | 语义 | SCSS Mixin 用法 |
|---|---|---|---|
| `sm` | `--bp-sm: 640px` | 手机 / 窄屏 | `@include bp-down(sm)`（`≤639px`）/ `@include bp-up(sm)`（`≥640px`） |
| `md` | `--bp-md: 768px` | 小平板 / 表格次要列裁切线 | `@include bp-down(md)`（`≤767px`）/ `@include bp-up(md)`（`≥768px`） |
| `lg` | `--bp-lg: 1024px` | 桌面常驻侧栏 ↔ 移动抽屉切换线 | `@include bp-down(lg)`（`≤1023px`）/ `@include bp-up(lg)`（`≥1024px`） |

- **体系唯一性**：新代码禁止新写体系外媒体查询像素（如 `480px`、`900px`、`1000px`）；JS 侧视口判断统一用 `useMediaQueryMatch` composable（`src/composables/useMediaQueryMatch.ts`），移动端壳层判定一律使用严格 `< 1024`（不用 `<=`）。
- **窄屏适配契约**：
  - 弹窗宽度一律 `min(Npx, calc(100vw - 32px))`；`BaseEditDialog` 在 `≤640px` 塌缩为单列且底栏按钮 `min-height: 44px`；
  - 顶部 Toast 已由 `primevue-overrides.scss` 全局限定 `max-width: calc(100vw - 40px)` 防右侧裁切；
  - `CrudDataTable` 窄屏保持横向滚动 + 右侧冻结操作列（`bp-down(sm)` 下隐藏 `.crud-action-label` 仅留图标并扩热区至 `36×36px`）；新建列表页按「核心列 `responsivePriority: 1`、次要列 `responsivePriority: 2`」标注（`<768px` 自动隐藏次要列，导出不受影响）；
  - 富文本（`src/components/rich-editor/index.vue` 已内置组件级降级）/ Monaco / ECharts / 签名画板等复杂控件在窄屏挂载 `<NarrowScreenHint />`（组件级已内置的禁止在消费页重复叠放）。

### 14.2 无障碍（WCAG 2.1 AA）底线
- **键盘导航**：交互触发器优先原生 `<button type="button">`（避免可点击 `<div>`/`<span>` 漏键盘）；不可替换容器时必须补 `role="button" tabindex="0"` + `Enter`/`Space` 监听，并提供可见 `:focus-visible` 描边。
- **PrimeVue Popover 锚定与插槽**：触发器禁止放进 PrimeVue `Popover` 的 default slot（不可见）；调用 `popover.show(event)` / `toggle(event)` 必须传原生事件锚点，关闭时焦点回归触发器。
- **读屏语义**：
  - 纯图标按钮必配国际化 `:aria-label`；弹层/菜单触发器加 `:aria-haspopup` 与 `:aria-expanded`；
  - 异步加载容器标 `:aria-busy`；状态提示用 `role="status"`、错误告警用 `role="alert"`；
  - 字段帮助说明经 `aria-describedby` 与输入控件关联（`FieldHelp` / `FormHelpText`）；
  - 所有 `<img>` 显式声明 `alt`（信息图写语义文案，装饰图写 `alt="" aria-hidden="true"`）。
- **减弱动态效果**：`src/theme/primevue-overrides.scss` 已全局声明 `@media (prefers-reduced-motion: reduce)` 将过渡与动画压缩至 `0.01ms`，禁止任何页面或脚本绕开。

---

## 15. 禁止事项

以下条款在代码审查与 AI 验收中属于**硬红线**，命中即打回：

1. **禁止引入第二 UI 框架或升级 PrimeVue 5.x**：不得引入 Element Plus / Ant Design Vue / Tailwind CSS，不得擅自解锁 Prime 系 7 包版本。
2. **禁止使用 Tailwind 假类名与误用 PrimeFlex `.grid`**：禁止 `items-center` / `flex-col` / `justify-between`；禁止把 PrimeFlex `.grid` 直接配 `.grid-cols-2/4` 而不显式声明 `display: grid`。
3. **禁止写 `severity="warning"`**：PrimeVue 组件必须用 `severity="warn"`（`check:frontend` 强拦）。
4. **禁止硬编码颜色与遗留变量/类**：禁止业务样式写死 `#03538f`、`#ffffff`、`color: #fff`、`bg-yellow-50`、`bg-orange-50`；禁止使用 `--p-surface-ground`、`--text-color-secondary`、`surface-100`、`surface-card`、`surface-ground`、`text-color-secondary`。
5. **禁止 `<Select>` 误写 `filterable` 或省略 `filter`**：非极简选项下拉必须用 PrimeVue `filter` prop；禁用回显不得沦为 placeholder 空白。
6. **禁止裸 `<InputText type="password">`** ：密码输入统一用 `<Password :feedback="false" toggleMask class="w-full">`。
7. **禁止在 `src/views/**` 直接调用 `useEditDialog`**：标准编辑弹窗一律复用 `BaseEditDialog`，非增改动作弹窗使用轻量独立 `Dialog`。
8. **禁止高危操作无分级保护**：删除/封禁/停服/重启/补发/发布/撤回/批量破坏操作严禁无确认直调、严禁漏 `type: 'danger'` 或对象标识、严禁无防连点 `loading`/`onAccept`。
9. **禁止图标与动作语义错配**：不得把编辑笔图标用于封禁/开服、播放图标用于停服，或混写 `pi-*` 与 `fa-*`。
10. **禁止查询类接口使用 GET 传参**：所有 `page`/`list`/`query`/`search`/`filter` 接口一律 `POST` body（`check:api` 强拦）。
11. **禁止硬编码中文与 5 语失步**：所有用户可见文字、按钮、错误、空态、`aria-label` 必须走 5 语 i18n（`zh-cn`/`en`/`zh-tw`/`ja`/`ko`），禁止复活已废弃的 `game.` i18n 命名空间（现为 `gameBusiness.`）。
12. **禁止未注册权限指令与错误权限后缀**：禁止 `v-auths` / `v-auth-all`；禁止把编辑按钮权限写成 `:edit`（必须是 `:update`）。
13. **禁止对雪花长 ID 使用 `Number()` 转换**：长整型 ID 全链路保持字符串透传，防 JS 精度丢失。
14. **禁止业务层重复弹错与明文泄露凭据**：不得对拦截器已处理的失败响应二次 `showError`；不得在列表、详情、日志或导出中回显明文凭据或 `AccessSecret`。
15. **禁止绕开无障碍与减弱动效**：不得移除 `alt`、`aria-label`、`:focus-visible` 或覆盖 `prefers-reduced-motion` 全局规则；不得在无 `lang="scss"` 的 `<style>` 块里使用 `$z-index-*` 或 `@include bp-*`。
16. **禁止以构建或 curl 替代真实浏览器验收**：任何影响用户可见行为的变更必须通过真实 Edge 浏览器 e2e 验证与截图留证。

---

## 16. AI 开发与验收

### 16.1 开发前必读与决策顺序
AI Agent 在新建或修改前端 UI 前，必须按顺序完成以下核对：
1. 阅读根 `AGENTS.md`、本文件 `DESIGN.md`、`gfx-doc/agent-handbook/INDEX.md`、`gfx-doc/dev/frontend-admin/spec.md`（若涉及登录页再读 `GameFrameX.Admin.Unified.Vue/DESIGN.md`）。
2. 确认目标页面归属 9 根运营中心目录之一，且不触碰 SuperAdmin 专属 `全局配置` 边界。
3. 从 §10 五类标准模板选型，确认是否复用 `SearchForm` + `CrudDataTable` + `BaseEditDialog` + `FieldHelp` + `ServerSelector`。
4. 涉及新增菜单、路由、权限码或错误码时，先核对后端 `GlobalMenuSeedData` 与 `ErrorCode` 契约再写前端。

### 16.2 AI 编码逐项自检表
提交前逐项核查（新建/改造页面强制全部满足，存量页面按触碰范围渐进收敛）：
- [ ] **色彩与暗色**：全量 `--p-*` 令牌，无硬编码色值、无 `surface-100`/`text-color-secondary`/`bg-yellow-50` 等亮色遗留，无 `severity="warning"`；图表取色来自 `src/theme/colors.ts` 且监听 `isIsDark`。
- [ ] **排版与数字**：最小字号 ≥ 12px，无新增 13px 杂轨；所有金额/数量/计数/可比数字列设 `numeric: true`；UID/订单号/密钥/JSON/时间戳用 `.tabular-nums` 或 `.font-mono`。
- [ ] **布局与断点**：CSS Grid 显式 `display: grid`，零 Tailwind 假类名；断点走 `bp-up`/`bp-down`（`<style scoped lang="scss">`）；弹窗宽 `min(Npx, calc(100vw - 32px))`；跨层 `z-index` 用 `$z-index-*`。
- [ ] **表单与组件**：必填星号由 `FormLabel` + `useRequiredFields` 渲染；非琐碎 `<Select>` 带 `filter`；密码用 `<Password toggleMask>`；字段说明用 `FieldHelp`/`FormHelpText`；图标从 `src/utils/icons.ts` 或标准 `fa-solid` 且语义准确。
- [ ] **表格与状态**：声明式 `:columns`，敏感列标 `sensitive: true`，新表标注 `responsivePriority`；区分无数据、筛选无结果与接口失败；局部加载用 `v-block-loading`。
- [ ] **运营安全**：权限三层闭环（`v-auth` / `auth()` / 后端 seed）；危险操作符合 §11.3 四级确认矩阵且防连点；5 语 i18n 同步且无新增硬编码中文。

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
3. DOM 断言目标数据、对齐/状态标签、表单校验拦截与危险确认交互符合预期；
4. 在亮色与暗色（`.dark`）双主题下核查无白字隐身、无刺眼亮色块、无横向溢出；
5. 证据自动落盘于 `GameFrameX.Admin.Unified.Vue/e2e/.e2e/`（`shot(page, '<label>')` 截图 + `report.json` + HTML 报告）。
6. 纯文档、静态规则或脚本治理（不改变任何渲染 UI 与运行时行为）可依 `gfx-doc/dev/frontend-admin/spec.md#browser-verification` 豁免浏览器 e2e，但必须执行全量路径/锚点/事实一致性自检并留证。

---

## 运营场景落地示例（已实现 / 新增要求 / 对应验收方法）

> 以下 4 类示例直接锚定 GameFrameX Admin 真实运营高频场景，清晰区分「仓库当前已实现」「本规范起新建/改造强制新增要求」与「可复现验收方法」。

### 示例 A：玩家查询与编辑（参考 `src/views/playerCenter/gameUserEntity/`）

#### 已实现
- 列表页已复用 `SearchForm`（显式 `:defaultSearchKey="false"`，常用筛选 `userId` / `userName`，高级筛选 `status` / `name`）+ `CrudDataTable`（声明式 `:columns`、`v-block-loading="loading"`、`showGridlines stripedRows`、`authPrefix="gameUserEntity"`、`showIdColumn`）+ `useCrudTable` + `usePrimeTablePage`。
- 编辑弹窗 `EditDialog.vue` 已复用 `BaseEditDialog`（含 `submitting` 防重与 `useRequiredFields` 自动必填星号）+ `TextField` + `FormLabel` + `FormField` + `FieldHelp` + `Select filter` + `<Message severity="error">` 校验提示。
- 封禁/解封行内动作已通过 `customActions` 绑定 `auth: 'ban'` / `'unseal'` 及行级状态 `visible` 门禁。

#### 新增要求
- **完整编辑闭环**：玩家编辑入口（如修改昵称/备注/状态）须通过 `CrudDataTable` `:actions="{ edit }"` 与 `gameUserEntity:update` 权限码正式接入，并明确区分新增（`addApi`）与编辑（`updateApi`），编辑态保持 `rowVersion` 乐观锁透传。
- **状态语义分级**：玩家状态列 `Tag` 必须按状态映射 `severity`（如正常=`success`、封禁=`danger`、异常/冻结=`warn`），禁止所有状态同为默认主色蓝。
- **危险封禁/解封升级为 L2 确认**：封禁动作按钮使用 `severity: 'danger'` 与 `fa-solid fa-lock` 图标（解封用 `fa-solid fa-lock-open` + `warn`）；`showConfirm` 必须传入 `{ type: 'danger', onAccept: () => ... }`，且确认文案必须带出目标玩家账号与 UID（如「确认封禁玩家【account / UID】？」），防止误封相邻行。
- **数字/时间与移动端分级**：UID 与 `createdTime` 启用 `.tabular-nums`；次要列（如创建时间、备注）标 `responsivePriority: 2`；枚举字典在 `onMounted` 加载一次，不随每次分页查询重复拉取。
- **筛选无结果区分**：有筛选条件查询返回 0 条时，提示「未找到匹配的玩家」并提供一键重置筛选操作。

#### 对应验收方法
1. **静态核查**：检查 `SearchForm` 含 `:defaultSearchKey="false"`、`Select` 含 `filter`、`EditDialog` 走 `BaseEditDialog` 且无 `useEditDialog` 直调、`showConfirm` 含 `type: 'danger'` 与 `onAccept`；运行 `pnpm run quality`。
2. **真浏览器 e2e 验收**：真实登录 → 菜单点击进入「玩家 → 玩家账号」→ 输入 UID/账号查询并断言 `POST /api/gameUser/page` 请求体与表格渲染 → 确认正常/封禁行 `Tag` severity 类名不同 → 点击编辑弹窗清空必填昵称点确定，断言被拦截且弹窗不关闭、无写请求 → 合法修改提交断言回显与列表刷新 → 点击封禁断言弹出 `danger` 确认框含目标玩家标识，取消后行状态不变，确认后按钮 loading 防重并完成状态切换 → 切换 `.dark` 截 `shot()` 核验对比度。

---

### 示例 B：批量危险操作权限与范围确认（参考 `src/views/system/config/index.vue`、`src/views/noticeCenter/mail/mailCampaignEntity/`）

#### 已实现
- 权限门禁雏形：`system/config/index.vue` 已用 `canBatchDelete = computed(() => auth('systemConfig:batchDelete'))` 同时控制多选复选框列（`selectionMode="multiple"`）与批量删除按钮显隐；翻页/查询/重置时已清空 `selectlist`；批量删除已使用 `showConfirm(..., { type: 'danger' })`。
- 单项广播高危确认雏形：`mailCampaignEntity` 已用独立 `PublishConfirmDialog` / `RevokeDialog` 承载发布前预估命中数预览（`Preview`）与不可逆警告，并由状态机严格控制按钮可见性；`gameAreaMerge` 已实现 Dry-Run 影响报告 + 双人复核 + 备份勾选确认。

#### 新增要求
- **权限双重门禁**：多选列与批量操作栏均受 `auth('<entity>:<batchAction>')` 控制，无批量权限账号不展示复选框与批量栏；后端接口同样强制校验权限与每条记录的归属范围。
- **上下文批量操作栏（吸收 IBM Carbon 规范）**：选中 ≥1 行后，在表格上方工具栏明确呈现批量栏，显示「已选 N 项」、可执行批量操作按钮与「清空选择」入口；批量激活时禁用或隐藏单行危险按钮，避免单行/批量混操作。
- **影响对象 / 区服 / 数量确认（L3 强确认弹窗）**：
  - 批量删除、批量封禁、批量发奖/邮件发布等 L3 危险操作，不得只用一句泛泛的「确认删除吗？」；
  - 必须弹出独立确认 `Dialog`（`:dismissableMask="false"`），清晰列出：**当前生效区服（或「全服」警示）**、**影响总数量（N 条 / 预估命中人数）**、**前 3–5 条代表性对象清单（名称/UID/ID + 超出折叠数）**，以及 PrimeVue `<Message severity="error|warn" :closable="false">` 不可逆说明；
  - 对高危不可逆操作（如批量删除配置、全服发奖/撤回、批量封禁），必须叠加**二次强确认**（填写操作原因必填，或勾选「已核对影响范围」/输入确认词如目标数量或实体关键标识后才启用确认键）；确认键使用 `severity="danger"` 并绑定 `:loading`。
- **执行结果与部分失败明细**：批量接口返回后，不可仅以单一「操作成功」Toast 掩盖部分失败；必须展示结构化执行结果（成功数、失败数；若存在失败项，在弹窗结果区或粘滞提示中列出每条失败对象 ID 与具体失败原因，支持复制排查，且已成功项从选中集剔除、列表自动刷新）。

#### 对应验收方法
1. **静态核查**：核验复选框列与批量按钮均绑定对应 `v-auth`/`auth()`；核验确认弹窗带 `:dismissableMask="false"`、使用 `<Message>` 而非 `bg-yellow-50`/`bg-orange-50`、确认按钮带 `:loading` 且受强确认条件门禁。
2. **真浏览器 e2e 验收**：
   - 无批量权限账号登录：断言页面不渲染多选复选框列与批量操作栏；
   - 有权账号登录：勾选 2 行 → 断言顶部批量栏出现「已选 2 项」与清空按钮 → 翻页断言选集自动清零 → 重新勾选点击批量危险操作 → 断言确认弹窗渲染区服/数量/对象摘要与不可逆 `<Message>`，未完成强确认前确认按钮 `disabled` → 完成强确认点击提交，断言单次批量 POST 请求与按钮 loading → 注入/构造部分失败响应（1 成功 1 失败），断言界面展示成功数/失败数与失败行明细而非仅弹成功 Toast，并 `shot()` 留证。

---

### 示例 C：加载 / 空态 / 异常态（参考 `src/components/crud-data-table/`、`src/views/dashboard/home/components/ServerHealthCard.vue`、`src/utils/http/shared.ts`）

#### 已实现
- 局部刷新加载：`CrudDataTable` 配合 `v-block-loading="loading"` 实现表格区域遮罩（`z-index: var(--z-index-block)`，已适配 `.dark`），不阻塞顶栏与侧边栏导航；按钮写操作通过 `:loading` 展示局部加载。
- 摘要卡三态示范：`ServerHealthCard.vue` 已显式拆分 `loadFailed`（`role="alert"`）、`loading || !loaded`（`role="status"`）、`servers.length === 0`（`role="status"`）与正常态，并保留刷新重试按钮；`BusinessOverview.vue` 在未加载或失败时指标显示 `—` 而非 `0`。
- 全局接口错误拦截：`src/utils/http/shared.ts` 已自动处理 `code === 401` 清 token 跳登录、业务错误码 `errors.codes.<code>` 5 语本地化 Toast。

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

### 示例 D：数字对齐（参考 `src/views/commerceCenter/webShop/index.vue`、`webShopOrder/index.vue`、`src/theme/primevue-overrides.scss`）

#### 已实现
- 全局工具类 `.tabular-nums`（`font-variant-numeric: tabular-nums`）已定义于 `src/theme/primevue-overrides.scss`。
- `CrudColumnConfig.numeric?: boolean` 已内置于 `CrudDataTable`（`src/components/crud-data-table/index.vue`）：`numeric: true` 自动给单元格添加 `bodyClass="tabular-nums"`，并在未显式传 `align` 时自动设置表头与单元格 `textAlign: 'right'`。
- 已示范落地页面：`commerceCenter/webShop/index.vue`（`price`/`realPrice`/`weight`/`sales`）、`commerceCenter/webShopOrder/index.vue`（`orderId`/`gameShopId`/`roleId`/`areaId`）及 `dashboard/home/` 全部 KPI 与时间读数。

#### 新增要求
建立按数据语义分层的统一数字对齐与等宽策略（新建与改造页面强制执行）：

| 数据类型 | 表格对齐 | 字体/数字特性 | 格式化规则 | 示例 |
|---|---|---|---|---|
| **金额 / 收入 / 价格** | **右对齐**（`numeric: true`） | `.tabular-nums` | 明确币种/单位（表头或前缀），固定小数位 + 千分位；避免无单位裸分值引起歧义 | `¥1,280.00` 或 `128,000`（列头标明「金额（分）」） |
| **数量 / 计数 / 在线人数 / 权重** | **右对齐**（`numeric: true`） | `.tabular-nums` | 整数千分位（`toLocaleString()`），无数据显 `—`（不把空值显 `0`） | `12,450` |
| **百分比 / 留存率 / 转化率** | **右对齐**（`numeric: true`） | `.tabular-nums` | 统一保留 1–2 位小数 + `%`（同列精度一致） | `42.80%` |
| **UID / 角色 ID / 订单号 / 雪花 ID** | 左对齐或右对齐（同表统一；纯编号/含前缀优先左对齐，与 `CrudDataTable` 内置 ID 列居中区分） | **`.font-mono` + `.tabular-nums`** | 严禁千分位逗号、严禁 `Number()` 截断；长 ID 支持单行完整可读或一键复制 | `1894520192837` |
| **绝对时间戳** | 左对齐（或居中，同表统一） | **`.tabular-nums`** | 固定 24 小时补零格式 `YYYY-MM-DD HH:MM:SS`（`formatUnix`），空值显 `—` | `2026-12-13 09:05:08` |

- **手写子表与摘要卡同步适用**：非 `CrudDataTable` 场景（如 `gameOrderEntity` 内的渠道/状态统计子表 `DataTable`、首页 KPI 卡）必须显式为表头与单元格加 `:headerStyle/:bodyStyle="{ textAlign: 'right' }"` 及 `bodyClass="tabular-nums"`。
- **表头与内容对齐一致**：右对齐数字列的列头必须同步右对齐（`CrudDataTable` `numeric: true` 已自动同步），避免「表头靠左、数字靠右」错位。

#### 对应验收方法
1. **静态核查**：检查所有金额、数量、人数、百分比、权重、排序号 `CrudColumnConfig` 是否声明 `numeric: true`；检查 UID/订单号/时间戳是否套用 `.tabular-nums` 或 `.font-mono`；检查手写 `<Column>` 是否使用 `headerStyle`/`bodyStyle` 而非无效的 `:align`。
2. **真浏览器 e2e 验收**：在包含多行不同位数金额/数量/时间/ID 的列表页中，使用 Playwright `getComputedStyle(el)` 断言数字列 `th` 与 `td` 的 `textAlign === 'right'` 且 `fontVariantNumeric.includes('tabular-nums')`，断言 UID/订单号完整字符串无科学计数法或末位精度丢失，并截取亮/暗双主题表格 `shot()` 目检纵向小数点与个位垂直对齐。
