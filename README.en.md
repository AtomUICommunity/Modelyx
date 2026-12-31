<p align="center">
  <img src=".github/images/modelyx.svg" alt="Modelyx" width="88" height="88" />
</p>

<h1 align="center">Modelyx</h1>

<p align="center">
  <a href="README.md">简体中文</a> · <strong>English</strong>
</p>

<p align="center">
  <strong>A cross-platform data modeling tool with publicly available source code</strong>
</p>

<p align="center">
  <a href="http://43.163.234.145/"><strong>Live demo</strong></a> ·
  <a href="#quick-start">Quick start</a> ·
  <a href="#ai-assisted-modeling">AI-assisted modeling</a> ·
  <a href="#team-collaboration">Team collaboration</a> ·
  <a href="#acknowledgments">Acknowledgments</a> ·
  <a href="LICENSE">MITNC-1.0</a>
</p>

Modelyx is a visual tool for conceptual, logical, and physical data modeling. Design a schema with entity-relationship diagrams or reverse engineer a model from an existing database or SQL script. You can also draw UML class diagrams, map business processes, and document enterprise architecture.

**Work with AI on the same canvas.** The desktop app’s built-in Model Context Protocol (MCP) server lets an AI assistant inspect the model you’re editing, including unsaved changes. If you grant write access, the assistant can create tables and edit columns. You can see the changes on the canvas, refine them, or undo them.

Modelyx runs on **Windows, macOS, Linux, and the web (WebAssembly)**.

![Modelyx in the dark IDE theme, with a multi-model project tree on the left, a physical data model in the center, and validation results below](.github/images/workbench-dark.png)

*Sample enterprise architecture project in the dark IDE theme*

## Key features

| Area | What you can do |
| --- | --- |
| Conceptual data models (CDM) | Define entities, attributes, identifiers, and relationships. Reuse data items to keep attribute definitions consistent. |
| Logical data models (LDM) | Design entity structures, identifying relationships, and inheritance before choosing a database engine. |
| Physical data models (PDM) | Define tables, columns, primary and foreign keys, indexes, views, stored procedures, and triggers. Use domains to standardize column types. |
| Model conversion and comparison | Convert between models and trace objects back to their sources. Preview differences and merge selected changes into an existing physical model. |
| Validation and impact analysis | Find modeling errors, follow object dependencies, and see how a change affects other models. |
| File compatibility | Open Modelyx JSON files and import SQL scripts or XML models such as `.cdm`, `.ldm`, and `.pdm`. Browse related models through `.prj` project references and `.sws` workspace folders. |
| Database connections | Connect to SQL Server, PostgreSQL, or MySQL from the desktop app to capture a snapshot of the database catalog. |
| DDL and migrations | Generate DDL for SQL Server, PostgreSQL, MySQL, Oracle, SQLite, SQL Anywhere, and other databases. Compare models and preview migration SQL. |
| Other modeling tools | Map business processes with swimlanes, create UML diagrams and XML schemas, model enterprise architecture and data movement, and track requirements and project dependencies. |
| Output and review | Generate C#, Java, TypeScript, or XSD. Create HTML or Markdown reports, preview page breaks, and export diagrams to PDF. |

## AI-assisted modeling

In the desktop app, open **AI → MCP Server**, enable the server, and paste the setup prompt into each AI client. Multiple clients under the same local account can share one window and its permissions. File tools follow the current PRJ folder or the containing folder of a standalone model. Workbench tools also work with unsaved models.

The server and editing are off by default. Select **Start MCP with Modelyx** to start the server when the app opens. Both automatic and manual starts remember your last edit setting. Team access requires separate permission each time. To return to read-only mode, stop the server, clear **Allow model edits**, and start it again.

Use the tab index from `workbench_status` as the optional `tab` argument to both `workbench_model` and `workbench_patch` to edit a specific tab. Non-conflicting edits can merge across the last eight consecutive MCP patches. On a conflict or expired revision, read the model again and check the target before retrying.

You can also run the MCP server as a standalone process. The web app has no menu for managing a local MCP server.

Open a model and try this read-only request first.

> Which tables in the current model have no primary key? Group the results by diagram and leave the model unchanged.

## Team collaboration

Team members can browse shared folders, submit models, compare revisions, and review version history. If two people edit the same revision, the second person to submit changes receives a conflict warning. You can connect the desktop app directly to a cloud-hosted or self-hosted team server.

Team collaboration requires an active team subscription. Each administrator or member uses one seat per account, shared across the desktop and web apps. Invited members don’t need a separate subscription.

## Quick start

- **Choose a language.** On first launch, choose 简体中文, English, or 日本語 in the desktop or web app. To switch later, open **Settings → Appearance and Language** (设置 → 外观与语言) and select **Done** to save. Model names, fields, and SQL stay unchanged.
- **Start modeling.** On the start screen, create a model, open a model, or open a project folder. Press `Ctrl+K` to search for commands or `F4` to validate your model.
- **Save all.** On desktop, press `Ctrl+Alt+S` to save changed local models in tab order. If you cancel or a save fails, Modelyx stops at that tab and keeps earlier saves. Commit team copies separately. A `.sws` workspace only stores references to existing model files.
- **Choose a default diagram.** In a CDM, LDM or PDM, open the diagram, choose **Model → Set current diagram as default**, and save. The model will reopen on that diagram without changing the diagram order.
- **Save validation rules.** Press `F4` to enable rules, change severity, or adjust automatic corrections. You can undo or redo these changes and save them in Modelyx JSON. In read-only reviews and native XML editing sessions, rule changes apply only to the current tab.
- **Open an existing project.** Choose **File → Open Project Folder** (文件 → 打开工程目录) and select the folder containing the project file and its models. In the browser, Modelyx reads the selected files locally and downloads a copy when you save.
- **Add an existing model.** Right-click a project or one of its folders in the Object Browser, choose **Add Existing Model…**, select a model such as a `.cdm` or `.pdm` file, and save the project. The project references the model in its current location. If the `.prj` file is read-only, check it out or save a copy.

<details>
<summary>Run from source</summary>

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). From the repository root, run the desktop app with the following command.

~~~bash
dotnet run --project src/Modeling.Desktop
~~~

For the web app, install the WebAssembly workload before starting the browser project.

~~~bash
dotnet workload install wasm-tools
dotnet run --project src/Modeling.Browser
~~~

</details>

## Contributing

We welcome bug reports, documentation improvements, and code contributions. When reporting a compatibility issue, include your operating system, Modelyx version, steps to reproduce the problem, expected behavior, and a minimal example with sensitive information removed. Please don’t upload production data, credentials, or project files you don’t have permission to share.

## Acknowledgments

Thanks to the authors, maintainers, and communities whose work makes it possible to use the same Modelyx workbench on the desktop and in the browser.

| Project | Contributors and contributions |
| --- | --- |
| [.NET](https://github.com/dotnet/runtime), [ASP.NET Core](https://github.com/dotnet/aspnetcore), and [MVVM Toolkit](https://github.com/CommunityToolkit/dotnet) | Microsoft, the .NET community, and the Community Toolkit team for the runtime, web framework, and MVVM tools |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) | The Avalonia team and contributors for the cross-platform UI framework and browser support |
| [AtomUI](https://github.com/AtomUI/AtomUI) and [Ant Design](https://github.com/ant-design/ant-design) | Qinware Technologies Ltd. and AtomUI contributors for UI controls and themes, and the Ant Design team for the design system |
| [Alibaba PuHuiTi](https://www.alibabafonts.com/) | The Alibaba PuHuiTi type designers and the maintainers of the AtomUI font package |
| [SkiaSharp](https://github.com/mono/SkiaSharp) and [HarfBuzz](https://github.com/harfbuzz/harfbuzz) | The maintainers and contributors behind graphics rendering and text shaping |
| [MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk) | The Model Context Protocol community and SDK authors for the tools that connect AI clients to Modelyx |
| [SqlClient](https://github.com/dotnet/SqlClient), [Npgsql](https://github.com/npgsql/npgsql), and [MySqlConnector](https://github.com/mysql-net/MySqlConnector) | Microsoft, Shay Rojansky and the other Npgsql authors, Bradley Grainger, and all contributors to these database drivers |
| [xUnit.net](https://github.com/xunit/xunit) and [VSTest](https://github.com/microsoft/vstest) | James Newkirk, Brad Wilson, and the teams maintaining these testing tools |

Thank you to everyone who shared anonymized examples, reported compatibility issues, or helped verify fixes.

## License

The original code of Modelyx is source-available under the [MIT + NO CLAUDE License (MITNC-1.0)](LICENSE). Section 2 excludes Anthropic and other specified parties. See the license for the full terms of use, modification and redistribution. Third-party libraries and fonts retain their respective licenses, including [AtomUI’s LGPL v3 license](https://github.com/AtomUI/AtomUI#license).
