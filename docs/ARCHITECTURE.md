# 架构说明

对应需求文档 `REQUIREMENTS.md` 第 7–9 节。本文件记录已经落地的实现，与需求文档的差异在第 6 节列出。

## 1. 工程结构

```
DevHub.slnx
Directory.Build.props        所有项目共用：net10.0、nullable、警告即错误、AOT/Trim 分析器
Directory.Packages.props     集中包版本管理 + 传递依赖安全锁定
NuGet.config                 仅 nuget.org（内网镜像下载原生包会超时）

src/
  DevHub.Core/      领域逻辑，无 UI 依赖，可单测
    Projects/       扫描、项目模型、启动配置模板
    Git/            git.exe 封装、porcelain v2 解析、分支名校验
    Processes/      进程执行、外部工具探测、Shell 命令构造、受管子进程
    Claude/         会话发现与解析、CLI 参数构造、路径约定
  DevHub.Data/      SQLite 存储与设置文件
  DevHub.App/       Avalonia 11 桌面应用（MVVM）
    Services/       组合根、崩溃日志
    ViewModels/     每页一个 ViewModel
    Views/          AXAML + 极薄 code-behind
tests/
  DevHub.Core.Tests/  78 个单元测试
```

依赖方向单向：`App → Data → Core`。Core 不引用任何第三方包。

## 2. 关键实现决策

### 2.1 Git 通过 `git.exe` 调用

`GitService` 把每条命令交给 `ProcessRunner`，参数以数组传递，绝不拼接命令行（NFR-07）。统一注入的环境变量：

| 变量 | 值 | 原因 |
|---|---|---|
| `GIT_TERMINAL_PROMPT` | `0` | 需要交互认证时直接失败，而不是挂住进程 |
| `GCM_INTERACTIVE` | `never` | 同上，针对 Git Credential Manager |
| `GIT_PAGER` | `cat` | 避免分页器阻塞 |
| `LC_ALL` | `C` | 固定英文输出，保证错误分类可解析 |

失败结果由 `GitOperationResult.FromExecution` 归类为冲突、需要认证、工作区脏、普通失败四类，UI 据此给出不同的处置选项。每个仓库的写操作由 `SemaphoreSlim` 串行化（FR-GIT-12）。

状态解析用 `git status --porcelain=v2 --branch`，解析逻辑在 `GitStatusParser` 中是纯函数，单测覆盖。合并/变基等进行中状态不走进程，直接读 `.git` 目录下的标记文件（`MERGE_HEAD`、`rebase-merge` 等），并正确处理 `.git` 是文件的工作树场景。

### 2.2 扫描器

`WorkspaceScanner` 用显式栈做迭代遍历，避免递归深度问题，支持取消与进度上报。每个目录只做一次 `GetFileSystemInfos()`。

命中项目标记后停止下探，`.sln` 目录除外：解决方案会继续向下扫描，子项目通过 `ParentPath` 关联到解决方案，不作为独立顶层项目重复出现。

跳过规则：排除名单、以 `.` 开头的目录、重解析点（符号链接与联接，防止环）。

### 2.3 Claude 会话发现

**目录名编码不可信。** 实测同一台机器上存在 `D--Work-ClientSaaS-Frontend-clientportal`（其 `cwd` 为小写 `d:\`）与 `d--Private-TV-repos-studycloud-admin-ui` 并存，驱动器盘符大小写不一致。因此项目归属一律读取记录中的 `cwd` 字段，并用不区分大小写、统一分隔符的方式比较（`ClaudePaths.PathsEqual`）。`EncodeProjectPath` 仅作辅助。

解析用 `JsonDocument` 按行读取，不依赖任何 POCO 映射，因此格式新增字段不会破坏解析，单行解析失败只标记 `ParseFailed` 而不中断（FR-CL-01）。同时过滤掉 `isMeta` 的本地命令回显、`isSidechain` 的子代理消息，以及 `<system-reminder>` 块，使"首条提示词"是用户真正输入的内容。

`ClaudeSessionIndex` 以（文件长度 + 最后写入时间）为键缓存解析结果，重复刷新只重读变化的文件。

### 2.4 终端与命令拼装

`ShellCommandBuilder` 为每种 Shell 生成参数数组，引号转义是纯函数且有单测：PowerShell 用 `''` 转义单引号并以 `Set-Location -LiteralPath` + 调用运算符 `&` 启动；Bash 用 `'\''` 转义。Windows Terminal 走 `-d <dir>` 再嵌套一个 PowerShell。cmd 只用于打开目录，不用于运行命令（其引号规则不可靠）。

### 2.5 存储

- 设置：`settings.json`，`System.Text.Json` 源生成上下文，原子写（写临时文件后 `File.Move` 覆盖）。
- 数据：SQLite，`PRAGMA journal_mode=WAL`，手写 SQL，`PRAGMA user_version` 做版本迁移。
- 重新扫描采用"先全部标记 `removed_at`，再逐条 upsert 清空标记"的方式，因此用户设置的收藏、显示名、标签在重扫后保留，消失的项目也不会被物理删除（有单测覆盖）。

### 2.6 AOT 兼容

所有项目开启 `IsAotCompatible`、Trim/AOT/SingleFile 分析器，`TreatWarningsAsErrors=true`，因此任何反射风险在编译期就会报错。具体做法：

- JSON 全部走源生成上下文，不用反射序列化。
- MVVM 用 CommunityToolkit 源生成器。
- Avalonia 开启 `AvaloniaUseCompiledBindingsByDefault`，每个 `DataTemplate` 都标注 `x:DataType`，不使用 ViewLocator 式的反射视图定位。
- 页面切换用静态 `TabControl`，不做运行时类型到视图的映射。
- 数据访问手写 SQL，不用 EF Core。

## 3. 线程模型

- 扫描、会话解析、进程调用全部在后台线程，`Task.Run` 或异步 I/O。
- 子进程输出与退出事件来自后台线程，统一用 `Dispatcher.UIThread.Post` 回到 UI 线程再改集合。
- UI 侧的 `await` 一律 `ConfigureAwait(true)`，库代码（Core/Data）一律 `ConfigureAwait(false)`。

## 4. 安全

- 不存储任何凭据，认证完全交给 Git 既有的 credential helper / SSH agent；需要交互时命令失败并提示用户去终端完成一次认证。
- 所有外部命令以参数数组传递，不经 shell 拼接。
- 命令日志记录命令行、耗时、退出码与输出，便于排错；不记录凭据。
- 依赖项的已知漏洞在构建时即为错误。当前锁定了两个传递依赖的修复版本：`SQLitePCLRaw.*` 2.1.14（GHSA-2m69-gcr7-jv3q）、`Tmds.DBus.Protocol` 0.95.2（GHSA-xrw6-gwf8-vvr9）。

## 5. 实测指标

发布命令（需要 Visual Studio 的 C++ 桌面开发工作负载提供 MSVC 链接器）：

```
dotnet publish src/DevHub.App/DevHub.App.csproj -c Release -r win-x64 -o publish/win-x64
```

若报 `vswhere.exe is not recognized`，把 `C:\Program Files (x86)\Microsoft Visual Studio\Installer` 加入 PATH 后重试。

| 指标 | 目标 | 实测 |
|---|---|---|
| 冷启动到窗口出现 | ≤ 1 s | 163–244 ms（三次） |
| 可执行文件体积 | — | 20.5 MB |
| 完整发布体积（不含 pdb） | — | 37.1 MB |
| 稳定后内存 | ≤ 150 MB | 私有 125 MB，工作集 148 MB |
| 单元测试 | ≥ 70% 核心覆盖 | 78 个测试全绿 |

## 6. 与需求文档的差异

| 需求 | 状态 | 说明 |
|---|---|---|
| FR-LN-06 优雅停止 | 部分实现 | 当前先 `CloseMainWindow()`，超时后 `Kill(entireProcessTree)`。真正的 CTRL_C 需要以 `CREATE_NEW_PROCESS_GROUP` 创建进程并调用 `GenerateConsoleCtrlEvent`，.NET 的 `Process` 不暴露创建标志，需自行 P/Invoke `CreateProcess`，留待后续 |
| FR-LN-08 全局快捷键 | 未实现 | 属 M5 |
| FR-WS-07 文件系统监听 | 未实现 | 属 M5，当前为手动与启动时扫描 |
| FR-CL-08 无头快速任务 | 未实现 | 参数构造已完成并有单测（`ClaudeCli.BuildHeadlessArguments`），尚未接入 UI 的流式输出面板 |
| FR-CL-11 设置表单化 | 以文本编辑实现 | `settings.json` 在"Claude 资源"页以带 JSON 校验的文本编辑器打开，尚未做成权限/钩子的结构化表单 |
| FR-CL-12 会话清理 | 未实现 | — |
| 第 5.4 节 HTTP 监控（M4） | 未实现 | 数据库表结构已建好，代理本体未开始 |
| FR-SET-03 多语言 | 未实现 | 当前仅中文，字符串内联在代码中 |
| FR-UI-04 托盘 | 未实现 | 属 M5 |
