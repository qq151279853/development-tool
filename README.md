# DevHub 开发者工作台

扫描本地项目、一键启动、做日常 Git 操作、管理 Claude Code 会话的 Windows 桌面工具。.NET 10 + Avalonia，Native AOT 发布。

文档：[需求](docs/REQUIREMENTS.md) ｜ [架构](docs/ARCHITECTURE.md)

## 已实现

- **项目扫描**：按若干根目录递归扫描，识别 .NET 解决方案与项目、Node、Python、Go、Rust、Java 以及裸 Git 仓库；自动排除 `node_modules`、`bin`、`obj` 等；结果存库，重扫保留收藏、显示名与标签。
- **按工作区与解决方案组织**：项目页顶部可切换工作区，只看其中一个或看全部；列表是树而不是平铺，解决方案下挂它的各个 `.csproj`，裸仓库下挂它包含的项目，可以嵌套到「仓库 → 解决方案 → 项目」三层。搜索命中子项目时仍会显示它所属的解决方案。
- **快速启动**：在编辑器、终端（Windows Terminal、PowerShell 7、Git Bash、cmd）、资源管理器中打开项目；按项目类型生成启动配置并在"运行中"页看实时输出、停止、重启。
- **按项目类型选编辑器**：自动探测 Visual Studio、VS Code、Rider、Cursor。.NET 项目默认用 Visual Studio 并直接打开 `.sln` 或 `.csproj`，其余项目默认用 VS Code 打开目录。打开按钮右侧的箭头可以临时换一个编辑器，设置页可以按项目类型固定指定。
- **Git**：分支与变更状态、获取、拉取（工作区脏时可选择贮藏后拉取）、切换分支、创建分支（带分支名实时校验、可选推送并跟踪）、合并（冲突时列出冲突文件并可中止）、删除本地分支、多仓库批量拉取。
- **Claude Code**：跨项目列出所有会话，按提示词全文搜索，继续或分叉会话，自定义标题、备注与置顶，只读预览会话内容；管理全局与项目级的自定义命令、子代理、`CLAUDE.md` 和 `settings.json`。
- **命令日志**：记录本工具执行过的每条外部命令及其输出，用于排查失败。

尚未实现的部分见[架构文档第 6 节](docs/ARCHITECTURE.md#6-与需求文档的差异)，其中最主要的是 HTTP 请求监控（需求 M4）。

## 环境要求

| 项 | 要求 |
|---|---|
| 操作系统 | Windows 10/11 x64 |
| 构建 | .NET SDK 10 或更高（本仓库在 SDK 11.0.100 上验证） |
| AOT 发布 | Visual Studio 的「使用 C++ 的桌面开发」工作负载（提供 MSVC 链接器） |
| 运行期可选 | `git` 与 `claude` 在 PATH 上；缺失时对应功能会提示并禁用 |

## 构建与运行

```bash
dotnet build                         # 构建全部
dotnet test                          # 78 个单元测试
dotnet run --project src/DevHub.App  # 调试运行
```

AOT 发布：

```bash
dotnet publish src/DevHub.App/DevHub.App.csproj -c Release -r win-x64 -o publish/win-x64
```

若报 `vswhere.exe is not recognized`，先把 `C:\Program Files (x86)\Microsoft Visual Studio\Installer` 加入 PATH。产物为单个 `DevHub.Desktop.exe`（约 20 MB）加 4 个原生依赖库，无需安装 .NET 运行时。名字刻意避开 `DevHub.exe`：Visual Studio 自带的 ServiceHub 扩展宿主正是这个名字。

## 首次使用

1. 启动后没有工作区时会直接停在「设置」页。
2. 点「添加工作区…」选一个存放项目的根目录，按需调整扫描深度与排除目录。
3. 回到「项目」页，扫描会自动开始。

数据位置：`%LOCALAPPDATA%\DevHub\`，其中 `settings.json` 为设置，`data.db` 为项目、会话索引与元数据，`logs\devhub.log` 为崩溃日志。设置环境变量 `DEVHUB_DATA_DIR` 可以把数据目录指到别处，便于隔离测试。本工具不读写 Claude 自己的会话文件，只读取。

## 设计上的几点取舍

- **Git 走 `git.exe` 而非 LibGit2Sharp**：直接继承用户已配置的凭据助手与 SSH，不必在工具内实现认证，行为与命令行一致。
- **不保存任何凭据**：需要交互认证时命令会立即失败并提示去终端完成一次认证，而不是挂起等待输入。
- **Claude 会话按文件内的 `cwd` 归属项目**，不解析会话目录名——实测目录名的盘符大小写并不可靠。
- **Visual Studio 探测按 IDE 产品过滤**：`vswhere -latest -products *` 会把 SQL Server Management Studio 当成最新的 Visual Studio，所以查询限定三个 IDE SKU，并校验返回的可执行文件确实是 `devenv.exe`。
- **会话索引持久化**：解析过的会话按文件长度与修改时间缓存在 SQLite 中，重启后只解析变化的文件；会话内容预览按需加载，切到该页才读。
- **构建时把依赖漏洞当错误**：已知高危的传递依赖被锁定到修复版本，而不是关闭告警。
