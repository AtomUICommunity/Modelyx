<p align="center">
  <img src=".github/images/modelyx.svg" alt="Modelyx" width="88" height="88" />
</p>

<h1 align="center">Modelyx</h1>

<p align="center">
  <strong>简体中文</strong> · <a href="README.en.md">English</a>
</p>

<p align="center">
  <strong>源码公开的跨平台数据建模工具</strong><br />
  A cross-platform data modeling tool with publicly available source code.
</p>

<p align="center">
  <a href="http://43.163.234.145/"><strong>在线演示</strong></a> ·
  <a href="#快速开始">快速开始</a> ·
  <a href="#ai-辅助建模">AI 辅助建模</a> ·
  <a href="#团队协作">团队协作</a> ·
  <a href="#致谢">致谢</a> ·
  <a href="LICENSE">MITNC-1.0</a>
</p>

Modelyx 是一款可视化数据建模工具，支持概念、逻辑和物理数据建模。你可以用实体关系图设计数据结构，也可以从已有数据库或 SQL 脚本生成模型。除了数据模型，Modelyx 还支持 UML 类图、业务流程图、企业架构图等多种图表。

**让 AI 和你在同一张画布上工作。** 通过桌面端内置的 MCP 服务，AI 可以直接检查你正在编辑的模型，包括尚未保存的改动。授予编辑权限后，它还能在画布上建表、调整字段。结果直接显示在工作台里，你可以继续编辑，也可以撤销。

支持 **Windows、macOS、Linux 和浏览器（WebAssembly）**。

![Modelyx 深空暗夜 IDE 工作台，左侧为多模型工程目录，中间为物理模型关系图，下方为校验结果](.github/images/workbench-dark.png)

*企业全模型架构示例 · 深空暗夜 IDE*

## 核心功能

| 建模与设计 | 主要能力 |
| --- | --- |
| 概念数据模型（CDM） | 定义实体、属性、标识符和关系，通过共享数据项统一字段定义 |
| 逻辑数据模型（LDM） | 在选定数据库之前梳理实体结构、标识关系与继承 |
| 物理数据模型（PDM） | 设计表、列、主外键、索引、视图、存储过程和触发器，通过域统一列类型 |
| 模型转换与比较 | 在模型间转换并追踪来源，更新已有物理模型时预览差异，按需合并 |
| 模型质量与影响分析 | 校验模型、定位问题，追踪对象依赖和跨模型变更影响 |
| 文件兼容 | 打开 Modelyx JSON、导入 SQL 脚本和 XML 模型（`.cdm`、`.ldm`、`.pdm` 等），按 `.prj` 工程引用和 `.sws` 工作区目录浏览多个模型 |
| 数据库连接 | 桌面端可连接 SQL Server、PostgreSQL 和 MySQL 读取目录快照 |
| 生成与迁移 | 为 SQL Server、PostgreSQL、MySQL、Oracle、SQLite、SQL Anywhere 等生成 DDL，比较模型并预览迁移 SQL |
| 跨模型设计 | 业务流程与泳道、UML、XML Schema、企业架构、数据移动、需求追溯与项目依赖 |
| 输出和评审 | 追踪跨模型影响，生成 C#、Java、TypeScript、XSD、HTML 或 Markdown，支持分页预览与 PDF 导出 |

## AI 辅助建模

在桌面端打开 **AI → MCP 服务**，启用服务并将安装提示词分别复制给各个 AI 客户端。同一系统用户的多个客户端可以同时连接一个工作台窗口，共享本次权限。文件工具自动使用当前 PRJ 所在目录，独立模型使用文件所在目录。未保存的模型仍可通过工作台工具读写。

服务和编辑权限默认关闭。勾选 **随 Modelyx 启动 MCP** 后，下次启动程序时会自动开启服务。自动和手动启动都会沿用上次的编辑设置，团队访问仍需每次单独授权。要恢复只读，请停止服务、取消勾选 **允许编辑模型**，再启用服务。

多个 AI 可通过 `workbench_status` 查看页签索引，向 `workbench_model` 和 `workbench_patch` 传入相同的 `tab` 来编辑指定页签。最近 8 次连续 MCP 补丁中的不冲突修改可自动合并。遇到冲突或版本失效时，请重新读取模型并核对目标。

内置 MCP 随桌面版一起更新。更新重启后，让 AI 客户端重新连接已启用的服务，调用 `workbench_status` 可核对 `mcpVersion`。安装路径不变时无需重新配置。便携版若换了目录，请用新版的安装提示词更新客户端路径。

单独部署的 MCP 服务使用独立更新通道。网页版不提供本机 MCP 控制菜单。

打开模型后，可以先让 AI 做一次只读检查。

> 检查当前模型中哪些表缺少主键，按图纸列出结果，不修改模型。

## 团队协作

团队成员可以浏览共享目录、提交模型、比较版本并查看历史。多人从同一版本编辑时，后提交的一方会收到冲突提示。团队服务支持云托管和客户自部署，桌面端可直连团队服务。

团队协作需要有效的团队订阅。管理员和成员按账号计席，同一账号在桌面和网页使用同一个席位。受邀成员无需另行购买。

## 快速开始

- **界面语言**　桌面版和网页版首次启动时可选择简体中文、English 或日本語。以后可在 **设置 → 外观与语言** 中切换，点击“完成”保存。语言切换不改动模型名称、字段或 SQL。
- **开始建模**　启动后可新建模型、打开模型或打开工程目录。进入模型后，按 `Ctrl+K` 搜索命令，按 `F4` 校验模型。
- **全部保存**　桌面端按 `Ctrl+Alt+S`，按页签顺序保存有改动的本地模型。取消或保存失败时停在对应页签，已保存的文件保留。团队工作副本仍需单独提交。保存 `.sws` 工作空间只记录已有文件的引用。
- **指定默认图纸**　在 CDM、LDM 或 PDM 中切换到目标图纸，选择 **模型 → 将当前图纸设为默认** 并保存。下次打开模型会直接进入该图纸，图纸顺序保持不变。
- **保存校验规则**　按 `F4` 调整规则启用状态、严重级别或自动更正选项，确认后可撤销和重做。保存 Modelyx JSON 可保留这些设置。只读评审和原生 XML 就地保存时，调整只在当前页签生效。
- **打开已有工程**　通过 **文件 → 打开工程目录** 选择包含工程文件和成员模型的目录。浏览器在本机读取所选文件，保存时下载副本。
- **添加现有模型**　在对象树中右键单击项目或项目内的目录，选择 **添加现有模型…**，选中已有的 `.cdm`、`.pdm` 等文件，再保存项目。此操作只登记引用，模型文件保留在原处。若 `.prj` 为只读，请先签出或另存项目副本。

<details>
<summary>从源码运行</summary>

安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，在仓库根目录运行桌面工作台。

~~~bash
dotnet run --project src/Modeling.Desktop
~~~

运行浏览器工作台还需要 WebAssembly 工作负载。

~~~bash
dotnet workload install wasm-tools
dotnet run --project src/Modeling.Browser
~~~

</details>

## 桌面更新

从 1.0.2 起，桌面版启动时查询 GitHub 稳定版本。设置环境变量 `MODELYX_UPDATE_SERVER=off` 可仅保留手动检查。

Windows 用户请先保存所有模型，再点击“更新并重启”。默认安装目录 `%LOCALAPPDATA%\Programs\Modelyx` 中的程序使用 MSI 升级。其他目录的便携版会在下载目录下解压并启动新版，保留旧目录。升级需要 Windows PowerShell，企业策略阻止运行时可从发布页手动安装。macOS 和 Linux 下载后仍需手动安装。

从 1.0.0 或 1.0.1 升级时，请先退出程序并手动运行一次新版 MSI。

## 参与贡献

欢迎提交问题、改进文档或贡献代码。报告兼容性问题时，请附上操作系统、Modelyx 版本、复现步骤、预期结果和脱敏后的最小示例。请勿上传生产数据、连接凭据或未获授权的工程文件。

## 致谢

感谢以下项目的作者、维护者和社区贡献者，让 Modelyx 能在桌面和浏览器中共用一套建模工作台。

| 项目 | 感谢 |
| --- | --- |
| [.NET](https://github.com/dotnet/runtime)、[ASP.NET Core](https://github.com/dotnet/aspnetcore) 与 [MVVM Toolkit](https://github.com/CommunityToolkit/dotnet) | Microsoft、.NET 社区和 Community Toolkit 团队提供运行时、服务框架和 MVVM 工具 |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) | Avalonia 团队和贡献者提供跨平台 UI 框架及浏览器支持 |
| [AtomUI](https://github.com/AtomUI/AtomUI) 与 [Ant Design](https://github.com/ant-design/ant-design) | Qinware Technologies Ltd. 和 AtomUI 贡献者提供控件与主题，感谢 Ant Design 团队的设计体系 |
| [阿里巴巴普惠体](https://www.alibabafonts.com/) | 阿里巴巴普惠体设计团队与 AtomUI 字体包维护者 |
| [SkiaSharp](https://github.com/mono/SkiaSharp) 与 [HarfBuzz](https://github.com/harfbuzz/harfbuzz) | 图形渲染和文字排版库的维护者与贡献者 |
| [MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk) | Model Context Protocol 社区与 SDK 作者提供 AI 工具接入能力 |
| [SqlClient](https://github.com/dotnet/SqlClient)、[Npgsql](https://github.com/npgsql/npgsql) 与 [MySqlConnector](https://github.com/mysql-net/MySqlConnector) | Microsoft、Shay Rojansky 等 Npgsql 作者、Bradley Grainger 和各驱动项目的贡献者 |
| [xUnit.net](https://github.com/xunit/xunit) 与 [VSTest](https://github.com/microsoft/vstest) | James Newkirk、Brad Wilson 和测试工具维护团队 |

也感谢提供脱敏示例、报告兼容性问题和参与验证的每一位使用者。

## 许可协议

Modelyx 的原创代码采用 [MIT + NO CLAUDE（MITNC-1.0）](LICENSE) 许可公开源码。第 2 条明确排除 Anthropic 等特定主体。使用、修改和再分发须遵守完整许可条款。第三方库和字体沿用各自的许可，包括 [AtomUI 的 LGPL v3 许可](https://github.com/AtomUI/AtomUI#license)。
