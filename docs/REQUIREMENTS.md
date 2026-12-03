# 开发者工作台 需求文档（PRD）

| 项目 | 内容 |
|---|---|
| 工作名 | DevHub（占位名，待定） |
| 文档版本 | v0.1 草稿 |
| 日期 | 2026-12-03 |
| 技术基线 | .NET 10 / C# 14 / Native AOT / Windows 11 |
| 状态 | 待评审 |

> 约定：**[需求]** 为必须满足的要求；**[假设]** 为未经确认、文档据此展开的前提；**[建议]** 为作者推荐但可替换的方案。待决策项统一汇总在第 11 节。

---

## 1. 背景与问题

日常开发中，一个开发者通常同时维护多个仓库（.NET、前端、脚本等），分散在若干根目录下。当前的工作流存在以下摩擦：

1. **找项目慢**：要在资源管理器、IDE 最近列表、终端之间来回切换才能定位到目标项目并打开。
2. **Git 高频操作分散**：拉代码、切分支、建分支、合并这些每天重复的动作需要进入终端或 IDE 的 Git 面板，跨多个项目时尤其繁琐。
3. **抓包调试门槛高**：想看某个本地服务发出的 HTTP 请求，需要手动配置系统代理或 Fiddler/HTTP Toolkit，而且系统级代理会把无关进程的流量一起抓进来。
4. **Claude Code 会话难管理**：目前以 Claude Code 为主要开发方式，但每个项目的会话只能靠 `claude --resume` 列表或记忆去找，无法跨项目查看、命名、标记、搜索；自定义命令（slash commands）、CLAUDE.md、权限设置分散在各个目录下。

本工具的目标是把这四件事收敛到一个启动快、占用低的桌面应用中。

## 2. 目标与成功标准

### 2.1 目标

- 一个入口管理所有本地项目：自动发现、快速打开、快速执行。
- Git 日常操作一键完成，不离开工具。
- 以"按进程注入代理"的方式启动项目并实时查看其 HTTP(S) 请求，不污染系统代理。
- 成为 Claude Code 的"会话管理器 + 启动器"：跨项目列出/恢复/命名/搜索会话，管理自定义命令与配置。
- Native AOT 发布，追求秒开与低内存。

### 2.2 成功标准（验收指标）

| 指标 | 目标值 | 说明 |
|---|---|---|
| 冷启动到项目列表可交互 | ≤ 1 s | AOT 发布包，SSD，缓存命中 |
| 首次全量扫描 | ≤ 3 s / 1 万个目录 | 排除 `node_modules`、`bin`、`obj`、`.git` 等后的遍历 |
| 空闲内存占用 | ≤ 150 MB | 主窗口打开、无抓包时 |
| Git 状态刷新 | ≤ 500 ms / 项目 | 分支、ahead/behind、脏文件数 |
| 代理吞吐 | 单连接 ≥ 50 MB/s，1000 条请求列表滚动不卡顿 | HTTP/1.1 明文 + TLS |
| 发布产物 | 单文件 exe，无需安装 .NET 运行时 | `PublishAot=true` |
| 自动化测试 | 核心服务（扫描、Git 封装、代理、会话解析）覆盖率 ≥ 70% | 不含 UI |

### 2.3 不做什么（Out of Scope，v1）

- 不替代 IDE：不提供代码编辑、调试、智能提示。
- 不做完整的 Git 客户端：不做交互式 rebase、cherry-pick、子模块管理、图形化历史（可在 v2 考虑）。
- 不做请求篡改/断点/Mock（HTTP Toolkit 的高级功能），v1 只做捕获、查看、重放。
- 不实现 HTTP/2、HTTP/3、gRPC 解析；HTTP/2 连接通过 ALPN 降级为 HTTP/1.1。
- 不做云同步、多用户、团队协作。
- 不抓取非当前工具启动的进程流量（不做系统代理、不做驱动级抓包）。
- 不自行调用 Anthropic API 对话；所有 AI 交互通过本机 `claude` CLI。

## 3. 用户与使用场景

**目标用户**：使用 Windows、以 Claude Code 为主要编码方式的个人开发者（首先是作者本人），技术栈以 .NET 为主，兼有 Node/前端项目。

典型场景：

| 编号 | 场景 | 期望 |
|---|---|---|
| S1 | 早上打开电脑，想把常用的 5 个仓库全部拉到最新 | 在列表多选，点"拉取"，看到每个仓库的结果与冲突提示 |
| S2 | 接到新需求，要在某项目基于 `Development` 开一个 feature 分支并开始用 Claude 开发 | 选中项目 → 新建分支 → 一键"用 Claude 打开"，终端在该目录以新会话启动 |
| S3 | 想继续昨天没做完的一个 Claude 会话，但忘了在哪个项目 | 在会话列表按关键字搜索首条提示词，找到后一键 `--resume` |
| S4 | 本地启动一个 BFF 服务，想看它调用下游 API 的请求和响应 | 选择启动配置并勾选"监控 HTTP"，服务以注入代理的方式启动，请求实时出现在列表中，可查看 header/body、可重放 |
| S5 | 为某个项目添加一个团队常用的 slash command | 在"Claude 命令"页新建，填 Markdown，保存到 `.claude/commands/` 下，立即可在 Claude 中使用 |
| S6 | 合并 `feature/x` 到 `Development` 时遇到冲突 | 工具提示冲突文件列表，提供"在 IDE 打开"/"中止合并"按钮，不要求在工具内解决冲突 |

## 4. 范围划分

| 阶段 | 内容 |
|---|---|
| **M1 骨架** | 工程结构、AOT 发布流水线、设置存储、工作区扫描、项目列表、快速启动（IDE/终端/自定义命令） |
| **M2 Git** | 状态展示、拉取/获取、切换分支、创建分支、合并、冲突提示、批量拉取 |
| **M3 Claude** | 会话发现与列表、恢复/新建/分叉会话、会话元数据（标题、标签、置顶）、搜索、自定义命令/CLAUDE.md/settings 管理、无头快速任务 |
| **M4 HTTP 监控** | 本地 MITM 代理、CA 生成与信任、按进程注入、请求列表与详情、过滤、重放、导出 HAR |
| **M5 打磨** | 文件系统监听增量更新、性能优化、托盘与全局快捷键、自动更新 |

M1–M3 构成 MVP；M4 技术风险最高（证书与各运行时的代理行为），单独排期。

## 5. 功能需求

需求编号格式：`FR-<模块>-<序号>`。模块：WS 工作区、LN 启动、GIT、HTTP、CL Claude、SET 设置、UI 通用。

### 5.1 工作区与项目扫描（WS）

- **FR-WS-01 [需求]** 用户可添加多个根目录作为"工作区"，每个工作区可单独设置扫描深度（默认 4 层）与排除规则。
- **FR-WS-02 [需求]** 扫描时按以下标记识别项目，命中即停止向下递归（除非该目录是 .sln 所在目录，需继续识别其子项目）：

  | 类型 | 标记文件 |
  |---|---|
  | .NET 解决方案 | `*.sln`, `*.slnx` |
  | .NET 项目 | `*.csproj`, `*.fsproj` |
  | Node | `package.json` |
  | Python | `pyproject.toml`, `requirements.txt` |
  | Go / Rust / Java | `go.mod` / `Cargo.toml` / `pom.xml`, `build.gradle(.kts)` |
  | 仅 Git 仓库 | `.git` 目录（无以上标记时识别为"通用仓库"） |

- **FR-WS-03 [需求]** 默认排除目录：`node_modules`、`bin`、`obj`、`.git`、`.vs`、`.idea`、`dist`、`build`、`target`、`packages`、`__pycache__`、`.venv`。用户可增删。
- **FR-WS-04 [需求]** 每个项目记录：名称、绝对路径、类型、所属 Git 仓库根（可能与项目目录不同）、最近打开时间、是否收藏、自定义标签、自定义显示名。
- **FR-WS-05 [需求]** 扫描结果缓存到本地数据库；启动时先展示缓存，再后台增量刷新，刷新完成后以差异方式更新列表（新增/删除/移动）。
- **FR-WS-06 [需求]** 提供手动"重新扫描"与单工作区"重新扫描"。
- **FR-WS-07 [需求]** 支持 `FileSystemWatcher` 监听工作区根目录的新增/删除（M5），监听失败时回退为手动刷新并提示。
- **FR-WS-08 [需求]** 列表支持：按名称/路径模糊搜索（含拼音首字母 **[建议]**）、按类型/标签/工作区筛选、按最近打开/名称排序、收藏置顶。
- **FR-WS-09 [需求]** 项目卡片显示：类型图标、名称、相对路径、当前分支、脏文件数、ahead/behind、最近打开时间。
- **FR-WS-10 [需求]** 扫描在后台线程执行，可取消；扫描过程显示进度（已遍历目录数 / 已发现项目数）。

### 5.2 快速启动（LN）

- **FR-LN-01 [需求]** 每个项目提供快捷动作：在 IDE 打开、在终端打开、在资源管理器打开、复制路径、用 Claude 打开。
- **FR-LN-02 [需求]** IDE 自动探测：Visual Studio（通过 `vswhere`）、VS Code（`code`）、Rider（JetBrains Toolbox 路径）、Cursor。用户可在设置中添加任意可执行程序作为"打开方式"，并按项目类型设置默认 IDE。
- **FR-LN-03 [需求]** 终端支持 Windows Terminal（`wt -d <path>`）、PowerShell 7、cmd、Git Bash；用户可设默认。
- **FR-LN-04 [需求]** 每个项目可定义多个"启动配置"（Launch Profile）：名称、命令、参数、工作目录、环境变量、是否启用 HTTP 监控（见 5.4）、启动后是否自动打开 URL。
- **FR-LN-05 [需求]** 根据项目类型生成默认启动配置模板：.NET → `dotnet run --project <csproj>`；Node → 读取 `package.json` 的 `scripts` 生成每个脚本一个配置；其他类型为空模板。
- **FR-LN-06 [需求]** 启动的进程在"运行中"面板展示：PID、启动时间、CPU/内存、标准输出/错误实时日志（环形缓冲，默认保留 5000 行），支持停止（先 `CTRL_C` 优雅退出，超时后 kill 进程树）、重启。
- **FR-LN-07 [需求]** 应用退出时提示仍有运行中的进程，用户选择"全部停止"或"保留运行"（保留时子进程脱离本应用）。
- **FR-LN-08 [需求]** 全局快捷键（默认 `Ctrl+Alt+Space`）呼出快速启动面板：输入即搜项目，`Enter` 执行默认动作，`Ctrl+Enter` 展开动作菜单（M5）。

### 5.3 Git 基本功能（GIT）

- **FR-GIT-00 [建议]** 全部 Git 操作通过调用本机 `git.exe` 实现（原因见 7.3），工具启动时检测 `git` 是否可用并显示版本；不可用时 Git 相关功能禁用并提示安装。
- **FR-GIT-01 [需求]** 状态：当前分支、detached 状态、upstream、ahead/behind、已暂存/未暂存/未跟踪文件数、是否处于 merge/rebase 中。使用 `git status --porcelain=v2 --branch` 解析。
- **FR-GIT-02 [需求]** 拉取：`git pull`，拉取策略（merge/rebase/ff-only）读取仓库配置，可在设置中覆盖。拉取前检测工作区是否脏，脏时给出"stash 后拉取 / 继续 / 取消"选项。
- **FR-GIT-03 [需求]** 获取：`git fetch --all --prune`。
- **FR-GIT-04 [需求]** 批量拉取：对多选项目并行执行（默认并发 4），逐项显示成功/失败/冲突，失败项可单独重试。
- **FR-GIT-05 [需求]** 分支列表：本地分支、远程分支，显示最后提交时间与作者；支持搜索；标记当前分支与默认分支。
- **FR-GIT-06 [需求]** 切换分支：`git switch <branch>`；切换到远程分支时自动创建跟踪分支。工作区脏时同 FR-GIT-02 处理。
- **FR-GIT-07 [需求]** 创建分支：输入分支名，选择起点（当前 HEAD / 任意本地或远程分支 / 标签），可勾选"创建后切换"与"推送并设置 upstream"。分支名按 `git check-ref-format` 校验，不合法时实时提示。
- **FR-GIT-08 [需求]** 合并：选择源分支合并到当前分支，`git merge [--no-ff]`。成功显示摘要；冲突时列出冲突文件，提供"在 IDE 打开"、"中止合并（`git merge --abort`）"。工具内不提供冲突编辑器。
- **FR-GIT-09 [需求]** 删除本地分支（已合并才允许无确认删除，未合并需二次确认并使用 `-D`）。
- **FR-GIT-10 [需求]** 所有 Git 命令执行记录写入"操作日志"面板（命令、耗时、退出码、stdout/stderr），便于排错。
- **FR-GIT-11 [需求]** 凭据：不在工具内保存任何凭据，完全依赖 Git 已配置的 credential helper / SSH agent。需要交互输入时（如首次 HTTPS 认证）命令以 `GIT_TERMINAL_PROMPT=0` 执行并失败，工具提示用户在终端完成一次认证。
- **FR-GIT-12 [需求]** 长时间操作（pull/fetch/merge）可取消（kill 进程）；并发保护：同一仓库同一时间只允许一个写操作。

### 5.4 HTTP 请求监控（HTTP）

参照 HTTP Toolkit 的"按进程拦截"模型，而非系统代理。

- **FR-HTTP-01 [需求]** 内置本地 HTTP(S) 代理，监听 `127.0.0.1` 随机空闲端口（可固定）。仅接受本机连接。
- **FR-HTTP-02 [需求]** 启动配置勾选"监控 HTTP"时，以如下方式向子进程注入代理与 CA 信任（按运行时叠加，都是环境变量，不修改系统设置）：

  | 运行时 | 代理 | CA 信任 |
  |---|---|---|
  | .NET | `HTTP_PROXY` / `HTTPS_PROXY` / `ALL_PROXY` / `NO_PROXY` | 依赖 Windows 当前用户根证书存储 |
  | Node ≥ 24 | 同上 + `NODE_USE_ENV_PROXY=1` | `NODE_EXTRA_CA_CERTS=<ca.pem>` |
  | Node < 24 | **[建议]** 注入 `NODE_OPTIONS=--require <shim.js>`（shim 使用 global-agent 类逻辑） | 同上 |
  | Python（requests/httpx/urllib） | 同上 | `REQUESTS_CA_BUNDLE` / `SSL_CERT_FILE` |
  | curl / Go | 同上 | `CURL_CA_BUNDLE` / `SSL_CERT_FILE` |
  | Java | `JAVA_TOOL_OPTIONS=-Dhttp.proxyHost=... -Dhttps.proxyHost=...` | 需用户手动导入 cacerts，工具给出命令 |

  用户可在设置中查看并编辑这组注入规则。

- **FR-HTTP-03 [需求]** 首次启用 HTTPS 解密时生成本机专属 CA（RSA 2048 或 ECDSA P-256，有效期 1 年），私钥存放于用户配置目录并以 DPAPI 加密；经用户明确确认后导入"当前用户 → 受信任的根证书颁发机构"存储。提供"移除 CA"按钮。未信任时 HTTPS 请求仅记录 CONNECT 目标主机，不解密。
- **FR-HTTP-04 [需求]** 按主机动态签发叶子证书（含 SAN），内存缓存。ALPN 仅协商 `http/1.1`，使客户端不使用 HTTP/2。
- **FR-HTTP-05 [需求]** 支持 WebSocket 升级后的双向透传（记录为一条会话，v1 不解析帧）。
- **FR-HTTP-06 [需求]** 请求记录字段：时间、来源进程（PID/名称，来自启动配置）、方法、URL、状态码、耗时、请求/响应大小、Content-Type、请求/响应 header 与 body。body 超过 10 MB 时截断并标记。
- **FR-HTTP-07 [需求]** 列表实时追加，支持暂停/继续、清空；过滤：按方法、状态码、主机、URL 关键字、来源进程、Content-Type；支持"仅显示失败（≥400）"。
- **FR-HTTP-08 [需求]** 详情面板：header 表格、body 按 Content-Type 渲染（JSON 格式化并可折叠、表单解码、文本、十六进制），可复制为 cURL / 原始文本。
- **FR-HTTP-09 [需求]** 重放：对任意记录编辑方法/URL/header/body 后重新发送（直接从工具发出，不经代理），结果作为新记录加入列表并标记"重放"。
- **FR-HTTP-10 [需求]** 导出：选中或全部记录导出 HAR 1.2；导入 HAR 以只读方式查看。
- **FR-HTTP-11 [需求]** 记录持久化到 SQLite，按会话（每次启动监控为一个会话）组织；可设置保留天数与最大体积，超出自动清理。
- **FR-HTTP-12 [需求]** gzip/br/deflate 响应自动解压后展示，保留原始大小信息。
- **FR-HTTP-13 [需求]** 代理异常（上游不可达、TLS 握手失败、证书未信任）在记录中以明确错误类型展示，而非静默丢弃。

### 5.5 Claude Code 集成（CL）

全部基于本机 `claude` CLI（当前检测到 2.1.268）。不调用 Anthropic API，不读取或存储 API key。

- **FR-CL-00 [需求]** 启动时检测 `claude` 是否可用并显示版本；不可用时该模块禁用并给出安装指引链接。
- **FR-CL-01 [需求]** 会话发现：读取 `%USERPROFILE%\.claude\projects\<编码后的项目路径>\*.jsonl`，并关联到工作区中的项目（通过记录中的 `cwd` 字段匹配）。同时读取 `%USERPROFILE%\.claude\history.jsonl` 获取各会话的首条/最近提示词。**[假设]** 该文件格式未公开、随版本变化，解析必须容错：未知字段忽略，解析失败的文件标记为"无法读取"而非中断。
- **FR-CL-02 [需求]** 会话列表字段：会话 ID、所属项目、首条提示词（截断）、最近活动时间、消息数、创建时的 Git 分支、Claude 版本、文件大小。支持按项目分组、按时间排序、全文搜索提示词。
- **FR-CL-03 [需求]** 会话元数据（由本工具维护，存 SQLite，以会话 ID 为键）：自定义标题、标签、置顶、备注、归档。不修改 Claude 自己的文件。
- **FR-CL-04 [需求]** 恢复会话：在项目目录以终端打开 `claude --resume <id>`；"分叉"使用 `--resume <id> --fork-session`；"继续最近"使用 `--continue`。
- **FR-CL-05 [需求]** 新建会话：可选模型（`--model`）、权限模式（`--permission-mode`）、附加目录（`--add-dir`）、效果级别（`--effort`）、初始提示词；这些组合可保存为"启动预设"。
- **FR-CL-06 [建议]** 终端承载方式分两步：v1 在外部终端（Windows Terminal / PowerShell）打开；v2 通过 ConPTY 在应用内嵌入终端面板，使会话与项目、Git、HTTP 面板并排。
- **FR-CL-07 [需求]** 会话预览：在工具内以只读方式渲染 `.jsonl` 中的用户/助手消息（Markdown 渲染，工具调用折叠显示），用于不打开终端就回忆上下文。
- **FR-CL-08 [需求]** 无头快速任务：在项目卡片上输入一句提示词，以 `claude -p --output-format stream-json` 执行，流式结果在侧栏展示；可指定 `--allowedTools` 白名单；默认只读工具集，写操作需用户在预设中显式开启。
- **FR-CL-09 [需求]** 自定义命令管理：扫描并列出 `~/.claude/commands/*.md`（全局）与 `<project>/.claude/commands/*.md`（项目级）；支持新建、编辑（带 frontmatter 校验）、复制到另一作用域、删除。同样方式管理 skills（`.claude/skills/<name>/SKILL.md`）与 agents（`.claude/agents/*.md`）。
- **FR-CL-10 [需求]** CLAUDE.md 管理：显示全局与项目级 CLAUDE.md，内置编辑器（纯文本 + Markdown 预览），项目不存在时提供从模板创建。
- **FR-CL-11 [需求]** 设置管理：以表单方式查看/编辑 `settings.json` 与 `settings.local.json` 的权限（allow/deny 列表）、环境变量、hooks；保存前做 JSON 校验并保留未知字段。
- **FR-CL-12 [需求]** 会话清理：按项目/时间批量删除会话文件（移动到回收站而非直接删除），并显示可释放空间。
- **FR-CL-13 [需求]** 当会话文件在外部变化（正在进行的会话持续写入）时，列表中对应条目的时间与消息数自动更新（文件监听，防抖 1 s）。

### 5.6 设置与通用（SET / UI）

- **FR-SET-01 [需求]** 设置以 JSON 存于 `%LOCALAPPDATA%\<AppName>\settings.json`；数据库位于同目录 `data.db`；支持导出/导入设置。
- **FR-SET-02 [需求]** 主题：跟随系统 / 亮 / 暗。
- **FR-SET-03 [需求]** 语言：简体中文、英文（资源文件，v1 可先只做中文但结构预留）。
- **FR-UI-01 [需求]** 主布局：左侧导航（项目 / 运行中 / Git / HTTP / Claude / 设置），顶部全局搜索，底部状态栏（git/claude 版本、代理状态、后台任务）。
- **FR-UI-02 [需求]** 全键盘可操作：所有列表支持方向键与 `Enter`，命令面板 `Ctrl+K`。
- **FR-UI-03 [需求]** 所有耗时操作显示进度且可取消；错误以非阻塞通知展示，附"查看日志"。
- **FR-UI-04 [需求]** 最小化到托盘可选；托盘菜单包含收藏项目的快速打开。
- **FR-UI-05 [需求]** 窗口尺寸、位置、各面板宽度持久化。

## 6. 非功能需求

| 编号 | 需求 |
|---|---|
| NFR-01 | 目标框架 `net10.0-windows`，`PublishAot=true`，`IsAotCompatible=true`，`TrimMode=full`，启用 AOT/Trim 分析器，CI 中 AOT 警告视为错误 |
| NFR-02 | 单文件、自包含、x64（arm64 作为可选发布目标） |
| NFR-03 | 不使用运行时反射驱动的库：序列化用 `System.Text.Json` 源生成；MVVM 用 CommunityToolkit.Mvvm 源生成；UI 绑定用编译时绑定；DI 使用手写组合根或源生成容器 |
| NFR-04 | 所有外部进程调用（git、claude、用户命令）带超时与取消，输出以流方式读取，防止死锁 |
| NFR-05 | 磁盘 I/O 与进程调用一律异步，UI 线程不做阻塞等待 |
| NFR-06 | 日志：滚动文件日志，默认 Information 级，可切 Debug；不记录请求 body、不记录凭据 |
| NFR-07 | 安全：代理仅监听回环；CA 私钥 DPAPI 加密；工具自身不发起任何外网请求（自动更新除外且默认关闭）；用户输入传给 shell 时一律以参数数组传递，不拼接命令行字符串 |
| NFR-08 | 隐私：抓包数据与会话内容只存本机；导出由用户显式触发 |
| NFR-09 | 可测试性：扫描、Git 解析、代理协议处理、会话解析为纯逻辑类库，可在无 UI 下单测 |
| NFR-10 | 崩溃时写入 dump 与日志路径提示，不丢失已持久化数据（SQLite WAL 模式） |

## 7. 技术方案与约束

### 7.1 环境事实（本机检测，2026-12-03）

| 项 | 值 |
|---|---|
| .NET SDK | 9.0.314、11.0.100（无 10.x SDK，但 11 SDK 可编译 `net10.0`） |
| .NET 10 运行时 | 10.0.8、10.0.15 已安装 |
| Git | 2.50.1.windows.1 |
| Claude Code | 2.1.268 |
| 会话目录 | `~/.claude/projects/<路径编码>/<sessionId>.jsonl`，路径编码规则为把 `:`、`\` 替换为 `-`（如 `D--Private-AV`） |

**[假设]** 开发机需安装 Visual Studio 2022 "使用 C++ 的桌面开发"工作负载，Native AOT 链接依赖其 MSVC 链接器。

### 7.2 UI 框架 **[建议：Avalonia 11.x]**

| 候选 | AOT 支持 | 优点 | 风险 |
|---|---|---|---|
| **Avalonia 11** | 官方支持（编译绑定 + trimming） | 跨平台可能、社区控件多、XAML 熟悉 | 原生观感略弱于 WinUI；嵌入终端控件需自研或引入第三方 |
| WinUI 3 (Windows App SDK ≥ 1.6) | 官方支持 | 原生 Fluent 观感 | 仅 Windows；工具链更重；部分控件 AOT 问题仍在修复 |
| WPF | 不支持 AOT | 最成熟 | 直接违反 AOT 目标，排除 |
| Terminal.Gui (TUI) | 支持 | 极轻 | 抓包详情、Markdown 预览体验差，排除 |

推荐 Avalonia：满足 AOT，后续若需 macOS 版本成本最低。

### 7.3 Git 实现方式 **[建议：调用 git.exe]**

对比 LibGit2Sharp：原生绑定在 trimming/AOT 下需额外处理；不走用户已有的 credential helper 与 SSH 配置，认证要自己实现；行为与命令行可能不一致。调用 `git.exe` 则零配置继承用户环境，输出格式（`--porcelain`）稳定可解析。代价是每次操作有进程启动开销（约 30–80 ms），对本工具的交互频率可接受。

### 7.4 HTTP 代理 **[建议：自研，基于 System.Net.Sockets + SslStream]**

现有 .NET 代理库（如 Titanium.Web.Proxy）未验证 AOT 兼容性且维护停滞。自研范围：HTTP/1.1 解析、CONNECT 隧道、TLS 中间人（`SslStream` + `CertificateRequest` 签发证书）、WebSocket 透传。预估核心代码 2–3k 行，是 M4 的主要工作量。

### 7.5 存储

- 设置：`System.Text.Json` + 源生成上下文。
- 数据：SQLite，使用 `Microsoft.Data.Sqlite`（`SQLitePCLRaw.bundle_e_sqlite3` 已验证 AOT 可用），手写 SQL；不用 EF Core（AOT 支持仍为实验性）。

### 7.6 工程结构 **[建议]**

```
src/
  DevHub.Core/          领域模型、扫描、Git 封装、Claude 会话解析、进程管理（无 UI 依赖）
  DevHub.Proxy/         HTTP 代理与证书
  DevHub.Data/          SQLite 访问、设置
  DevHub.App/           Avalonia UI（Views / ViewModels）
tests/
  DevHub.Core.Tests/
  DevHub.Proxy.Tests/
docs/
  REQUIREMENTS.md       本文档
  ARCHITECTURE.md       （M1 产出）
```

### 7.7 关键第三方依赖候选

| 用途 | 候选 | AOT 状态 |
|---|---|---|
| UI | Avalonia 11.3+ | 支持 |
| MVVM | CommunityToolkit.Mvvm 8.x | 支持（源生成） |
| SQLite | Microsoft.Data.Sqlite 10.x | 支持 |
| Markdown 渲染 | Markdig（纯托管）+ 自绘或 Markdown.Avalonia | 需验证 trimming 警告 |
| JSON 高亮 | 自研（简单 tokenizer） | — |
| 日志 | Microsoft.Extensions.Logging + 自写文件 sink | 支持 |

任何新依赖引入前需在 AOT 发布配置下编译通过且无 IL 警告，作为 PR 门槛。

## 8. 架构概览

```
┌──────────────────────── DevHub.App (Avalonia) ────────────────────────┐
│  项目页   运行中   Git 面板   HTTP 面板   Claude 面板   设置            │
└───────┬──────────┬──────────┬───────────┬────────────┬───────────────┘
        │          │          │           │            │
┌───────▼──────────▼──────────▼───────────▼────────────▼───────────────┐
│ DevHub.Core                                                          │
│  WorkspaceScanner  ProcessLauncher  GitService  ClaudeSessionStore   │
│  (目录遍历/缓存)   (子进程/日志/环境注入) (git.exe 封装) (jsonl 解析/监听)│
└───────┬──────────────────┬──────────────────────────┬────────────────┘
        │                  │                          │
┌───────▼───────┐  ┌───────▼────────┐        ┌────────▼────────┐
│ DevHub.Data   │  │ DevHub.Proxy   │        │ 外部进程         │
│ SQLite / JSON │  │ MITM 代理 / CA │        │ git / claude /  │
└───────────────┘  └────────────────┘        │ IDE / 用户命令   │
                                             └─────────────────┘
```

## 9. 数据模型（核心表）

| 表 | 关键字段 |
|---|---|
| `workspace` | id, root_path, max_depth, exclude_json, last_scan_at |
| `project` | id, workspace_id, path, name, display_name, kind, git_root, favorite, tags_json, last_opened_at, removed_at |
| `launch_profile` | id, project_id, name, command, args_json, cwd, env_json, http_capture, open_url |
| `claude_session_meta` | session_id (PK), project_id, title, tags_json, pinned, archived, note, updated_at |
| `http_capture_session` | id, project_id, launch_profile_id, started_at, ended_at |
| `http_exchange` | id, capture_session_id, started_at, duration_ms, pid, method, url, host, status, req_headers, req_body(blob), resp_headers, resp_body(blob), error, replayed_from |

## 10. 风险与应对

| 风险 | 影响 | 应对 |
|---|---|---|
| Claude 会话 jsonl 格式变更 | 会话列表失效 | 容错解析 + 版本字段检测；只依赖少数稳定字段（`type`、`message`、`timestamp`、`cwd`、`sessionId`） |
| 第三方库不兼容 AOT | 发布失败或运行时崩溃 | 每个依赖进入前做 AOT 发布验证；核心功能尽量自研或用 BCL |
| CA 证书信任带来的安全顾虑 | 用户不敢启用 HTTPS 解密 | 私钥 DPAPI 加密、随时可移除、仅当前用户存储、仅回环监听，并在 UI 明示 |
| 各语言运行时的代理行为差异 | 部分进程抓不到 | 注入规则可配置；UI 显示"该运行时的已知限制"；记录 CONNECT 失败原因 |
| 嵌入终端技术难度 | Claude 体验割裂 | v1 外部终端，v2 ConPTY；预留面板位置 |
| 大工作区扫描慢 | 首屏延迟 | 缓存优先 + 后台增量；深度与排除规则可调 |
| 并发 Git 操作互相干扰 | 仓库状态损坏 | 每仓库写操作串行化（锁） |

## 11. 待决策项

| 编号 | 问题 | 建议 | 决策人 |
|---|---|---|---|
| D1 | UI 框架：Avalonia 还是 WinUI 3？ | Avalonia | 待定 |
| D2 | 产品名称 | 暂用 DevHub | 待定 |
| D3 | v1 是否必须包含 HTTP 监控（M4），还是先交付 M1–M3？ | 先 M1–M3，M4 独立迭代 | 待定 |
| D4 | Node < 24 的代理注入是否值得做 `NODE_OPTIONS` shim？ | v1 仅支持 Node ≥ 24 与 `NODE_EXTRA_CA_CERTS`，shim 列入 v2 | 待定 |
| D5 | 是否做 Git 提交/推送（当前范围只到合并）？ | v1 不做，提交交给 IDE/Claude | 待定 |
| D6 | 多语言是否 v1 落地 | 结构预留，v1 仅中文 | 待定 |
| D7 | 自动更新机制（GitHub Releases 检查）是否纳入 v1 | 纳入 M5，默认关闭 | 待定 |

## 12. 里程碑与验收

| 里程碑 | 交付物 | 验收 |
|---|---|---|
| M1 | 可 AOT 发布的空壳 + 扫描 + 项目列表 + 快速启动 | 冷启动 ≤ 1 s；三个真实工作区扫描正确；IDE/终端打开可用 |
| M2 | Git 面板 | S1、S2、S6 场景通过；并发拉取无状态损坏 |
| M3 | Claude 面板 | S3、S5 场景通过；至少解析当前机器全部现有会话且无崩溃 |
| M4 | HTTP 面板 | S4 场景通过：.NET 与 Node 24 项目的 HTTPS 请求可解密查看并重放；HAR 导出可被浏览器导入 |
| M5 | 打磨 | 全局快捷键、托盘、文件监听、性能指标达标 |

---

*下一步：确认第 11 节决策项（尤其 D1、D3），然后产出 `ARCHITECTURE.md` 与 M1 工程骨架。*
