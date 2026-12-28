using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Automation;
using Modeling.Application.CodeGen;
using Modeling.Application.Interop;
using Modeling.Application.Reporting;
using Modeling.Application.Sessions;
using Modeling.Database.Dialects;
using Modeling.Domain.Configuration;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Reporting;
using Modeling.Workbench.Services;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 工作台企业级扩展功能视图模型：涵盖自动化脚本控制台、C#/Java/TS 源码逆向、Word .docx/Excel/外部 XML/DBML 互操作、
/// PDM 同义词/权限/多维立方体可视化管理、14 套 .xdb 预设配置。
/// </summary>
public sealed partial class WorkbenchViewModel
{
    private readonly IModelAutomationScriptEngine _scriptEngine = new ModelAutomationScriptEngine();
    private readonly IOomCodeReverseEngineer _codeReverseEngineer = new OomCodeReverseEngineer();
    private readonly DocxReportGenerator _docxGenerator = new();
    private readonly ExcelSpreadsheetInteropService _excelInterop = new();
    private readonly ThirdPartyModelImporter _thirdPartyImporter = new();

    /// <summary>获取当前模型中的物理数据库同义词集合。</summary>
    public ObservableCollection<DatabaseSynonym> Synonyms { get; } = [];

    /// <summary>获取当前模型中的数据库角色/用户权限授予集合。</summary>
    public ObservableCollection<DatabaseGrant> Grants { get; } = [];

    /// <summary>获取当前模型中的多维星型/雪花模型立方体集合。</summary>
    public ObservableCollection<MultidimensionalCube> Cubes { get; } = [];

    /// <summary>获取内置 14 套企业级 DBMS <c>.xdb</c> 预设配置清单。</summary>
    public IReadOnlyList<DbmsProfile> BuiltinDbmsPresets { get; } = BuiltinDbmsProfileCatalog.GetAllPresets();

    /// <summary>获取或设置选中的内置 DBMS <c>.xdb</c> 预设配置。</summary>
    [ObservableProperty] private DbmsProfile? _selectedBuiltinDbmsPreset;

    /// <summary>获取或设置跨平台模型自动化脚本文本。</summary>
    [ObservableProperty] private string _automationScriptText =
        "# Modelyx 跨平台模型自动化脚本示例\n" +
        "PRINT \"开始检查模型：{Model.Name}（共 {Model.Tables.Count} 张表）\"\n" +
        "ADD AUDIT COLUMNS\n" +
        "CHECK MODEL";

    /// <summary>获取或设置自动化脚本控制台执行输出日志。</summary>
    [ObservableProperty] private string _automationScriptOutput = "点击“运行脚本”在单步可撤销事务内批量执行模型操作。";

    /// <summary>获取或设置源码逆向目标编程语言（0=C#、1=Java、2=TypeScript）。</summary>
    [ObservableProperty] private int _reverseCodeLanguageIndex;

    /// <summary>获取或设置待逆向解析的面向对象源代码文本。</summary>
    [ObservableProperty] private string _reverseSourceCodeText =
        "namespace Sales.Domain;\n\n" +
        "public interface IAuditable { void Touch(); }\n\n" +
        "public class Order : IAuditable\n{\n" +
        "    public long OrderId { get; set; }\n" +
        "    public decimal TotalAmount { get; set; }\n" +
        "    public void Touch() { }\n" +
        "}";

    /// <summary>获取或设置新增同义词名称输入。</summary>
    [ObservableProperty] private string _newSynonymName = string.Empty;

    /// <summary>获取或设置新增同义词目标对象输入。</summary>
    [ObservableProperty] private string _newSynonymTarget = string.Empty;

    /// <summary>获取或设置新增权限主体名称输入。</summary>
    [ObservableProperty] private string _newGrantPrincipal = "app_reader";

    /// <summary>获取或设置新增权限动词输入。</summary>
    [ObservableProperty] private string _newGrantPrivileges = "SELECT";

    /// <summary>获取或设置新增权限目标对象输入。</summary>
    [ObservableProperty] private string _newGrantTarget = string.Empty;

    /// <summary>获取或设置新增多维立方体名称输入。</summary>
    [ObservableProperty] private string _newCubeName = string.Empty;

    /// <summary>获取或设置新增多维立方体代码输入。</summary>
    [ObservableProperty] private string _newCubeCode = string.Empty;

    /// <summary>获取或设置外部快捷方式目标对象代码/ID 查询输入。</summary>
    [ObservableProperty] private string _externalShortcutLookupInput = string.Empty;

    /// <summary>获取当前可配置的报表模板定义。</summary>
    public ReportTemplateDefinition ActiveReportTemplate { get; } = new();

    /// <summary>在单步可撤销事务内执行跨平台模型自动化脚本。</summary>
    [RelayCommand]
    private void RunAutomationScript()
    {
        if (!TryBeginModelEdit("执行自动化脚本")) return;
        ScriptExecutionResult result = _scriptEngine.Execute(_session, AutomationScriptText);
        AutomationScriptOutput = string.Join(Environment.NewLine, result.OutputLines);
        StatusMessage = result.Success
            ? $"自动化脚本执行完成：共变更 {result.ModifiedCount} 项（可 Ctrl+Z 单步撤销）。"
            : $"自动化脚本执行失败：{result.ErrorMessage}";
    }

    /// <summary>将编辑框中的 C#/Java/TypeScript 源代码逆向解析为 OOM 类图并在新文档中打开。</summary>
    [RelayCommand]
    private void ReverseEngineerOomFromCode()
    {
        if (string.IsNullOrWhiteSpace(ReverseSourceCodeText))
        {
            StatusMessage = "请先粘贴或导入 C# / Java / TypeScript 源代码。";
            return;
        }

        TargetCodeLanguage lang = ReverseCodeLanguageIndex switch
        {
            1 => TargetCodeLanguage.Java,
            2 => TargetCodeLanguage.TypeScript,
            _ => TargetCodeLanguage.CSharp
        };

        ModelDocument oom = _codeReverseEngineer.ReverseEngineer(ReverseSourceCodeText, lang, $"逆向类图 ({lang})");
        OpenDocument(oom, null, null, [], isNew: true);
        StatusMessage = $"已从 {lang} 源码逆向生成 OOM 模型（共 {oom.OomClassifiers.Count} 个分类器、{oom.OomRelationships.Count} 条关系）。";
    }

    /// <summary>从本地磁盘选择 .cs / .java / .ts 源码文件并逆向生成 OOM 类图。</summary>
    [RelayCommand]
    private async Task ImportSourceCodeToOomAsync()
    {
        var picked = await ReadTextFileAsync("选择面向对象源代码文件", ["*.cs", "*.java", "*.ts"]);
        if (picked is not { } file) return;
        ReverseSourceCodeText = file.Content;
        ReverseCodeLanguageIndex = Path.GetExtension(file.FileName).ToLowerInvariant() switch
        {
            ".java" => 1,
            ".ts" => 2,
            _ => 0
        };
        ReverseEngineerOomFromCode();
    }

    /// <summary>将当前模型按可配置报表模板（.rmr）导出为原生 Microsoft Word <c>.docx</c> 文档。</summary>
    [RelayCommand]
    private async Task ExportWordDocxReportAsync()
    {
        if (!Workspace.HasDocuments) return;
        try
        {
            byte[] docxBytes = _docxGenerator.GenerateDocxBytes(CurrentDocument, ActiveReportTemplate);
            string? saved = await _platformService.SaveBinaryFileAsync(
                "导出 Word 报告 (.docx)",
                $"{SanitizeFileName(DocumentDisplayName)}_Spec.docx",
                "docx",
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                docxBytes);
            if (!string.IsNullOrWhiteSpace(saved))
            {
                StatusMessage = $"已导出原生 Word 文档：{saved}（{docxBytes.Length} 字节）。";
            }
        }
        catch (Exception ex)
        {
            ShowFileError("导出 Word 报告 (.docx)", ex.Message);
        }
    }

    /// <summary>将当前模型导出为多工作表 Excel 工作簿（SpreadsheetML .xls XML）。</summary>
    [RelayCommand]
    private async Task ExportExcelWorkbookAsync()
    {
        if (!Workspace.HasDocuments) return;
        string xml = _excelInterop.ExportToExcelWorkbookXml(CurrentDocument);
        var saved = await ExportTextFileAsync("导出 Excel 工作簿 (.xls)", $"{SanitizeFileName(DocumentDisplayName)}_Dictionary.xls", "xls", xml);
        if (saved is { } file) StatusMessage = $"已导出多工作表 Excel 字典：{file.LocalPath ?? file.FileName}。";
    }

    /// <summary>从 Excel SpreadsheetML（.xls）或 UTF-8 CSV 批量导入表与列到当前模型。</summary>
    [RelayCommand]
    private async Task ImportExcelOrCsvAsync()
    {
        if (!TryBeginModelEdit("导入 Excel/CSV 表结构")) return;
        var picked = await ReadTextFileAsync("导入 Excel 工作簿或 CSV", ["*.xls", "*.csv", "*.xml"]);
        if (picked is not { } file) return;

        int importedTables = 0, importedCols = 0;
        _session.ExecuteEdit("从 Excel/CSV 批量导入表结构", doc =>
        {
            (importedTables, importedCols) = _excelInterop.ImportIntoDocument(file.Content, doc);
        });
        StatusMessage = $"已从“{file.FileName}”导入 {importedTables} 张表、{importedCols} 个列（可单步撤销）。";
    }

    /// <summary>导入第三方建模工具文件（第三方 XML 或 DBML）并在新文档中打开。</summary>
    [RelayCommand]
    private async Task ImportThirdPartyModelAsync()
    {
        var picked = await ReadTextFileAsync("导入第三方模型 (.erwin / DBML)", ["*.dbml", "*.erwin", "*.xml"]);
        if (picked is not { } file) return;
        try
        {
            ModelDocument imported = file.FileName.EndsWith(".dbml", StringComparison.OrdinalIgnoreCase)
                ? _thirdPartyImporter.ImportDbml(file.Content, file.FileName)
                : _thirdPartyImporter.ImportEntityXml(file.Content, file.FileName);
            OpenDocument(imported, file.LocalPath ?? file.FileName, null, []);
            StatusMessage = $"已导入第三方模型“{file.FileName}”（{imported.Tables.Count} 张表、{imported.ForeignKeys.Count} 条外键）。";
        }
        catch (Exception ex)
        {
            ShowFileError($"导入第三方模型“{file.FileName}”", ex.Message);
        }
    }

    /// <summary>新增一条数据库同义词（Synonym）。</summary>
    [RelayCommand]
    private void AddSynonym()
    {
        if (!TryBeginModelEdit("新增同义词") || string.IsNullOrWhiteSpace(NewSynonymName)) return;
        string target = string.IsNullOrWhiteSpace(NewSynonymTarget)
            ? CurrentDocument.Tables.FirstOrDefault()?.GetQualifiedCode() ?? "dbo.Table1"
            : NewSynonymTarget.Trim();
        _session.ExecuteEdit($"新增同义词 {NewSynonymName}", doc =>
        {
            doc.Synonyms.Add(new DatabaseSynonym { Schema = "dbo", Name = NewSynonymName.Trim(), TargetObjectName = target });
        });
        NewSynonymName = string.Empty;
        StatusMessage = "已新增物理数据库同义词。";
    }

    /// <summary>删除指定同义词。</summary>
    [RelayCommand]
    private void RemoveSynonym(DatabaseSynonym? item)
    {
        if (item is null || !TryBeginModelEdit("删除同义词")) return;
        _session.ExecuteEdit($"删除同义词 {item.Name}", doc => doc.Synonyms.RemoveAll(s => s.Id == item.Id));
    }

    /// <summary>新增一条数据库角色/用户权限授予（Grant）。</summary>
    [RelayCommand]
    private void AddGrant()
    {
        if (!TryBeginModelEdit("新增权限授予") || string.IsNullOrWhiteSpace(NewGrantPrincipal)) return;
        string target = string.IsNullOrWhiteSpace(NewGrantTarget)
            ? CurrentDocument.Tables.FirstOrDefault()?.GetQualifiedCode() ?? "dbo.Table1"
            : NewGrantTarget.Trim();
        _session.ExecuteEdit($"授予权限 {NewGrantPrincipal}", doc =>
        {
            doc.Grants.Add(new DatabaseGrant
            {
                PrincipalName = NewGrantPrincipal.Trim(),
                Privileges = string.IsNullOrWhiteSpace(NewGrantPrivileges) ? "SELECT" : NewGrantPrivileges.Trim(),
                TargetObjectName = target
            });
        });
        StatusMessage = $"已为 {NewGrantPrincipal} 添加权限授予。";
    }

    /// <summary>删除指定权限授予。</summary>
    [RelayCommand]
    private void RemoveGrant(DatabaseGrant? item)
    {
        if (item is null || !TryBeginModelEdit("删除权限授予")) return;
        _session.ExecuteEdit($"删除权限 {item.PrincipalName}", doc => doc.Grants.RemoveAll(g => g.Id == item.Id));
    }

    /// <summary>基于当前模型首张表（或选中表）创建多维星型立方体（Cube）。</summary>
    [RelayCommand]
    private void AddMultidimensionalCube()
    {
        if (!TryBeginModelEdit("新增多维立方体") || CurrentDocument.Tables.Count == 0) return;
        string factId = SelectedTableId ?? CurrentDocument.Tables[0].Id;
        List<string> dims = CurrentDocument.Tables.Where(t => t.Id != factId).Take(3).Select(t => t.Id).ToList();
        if (dims.Count == 0) dims.Add(factId);
        string name = string.IsNullOrWhiteSpace(NewCubeName) ? $"分析立方体_{CurrentDocument.Cubes.Count + 1}" : NewCubeName.Trim();
        string code = string.IsNullOrWhiteSpace(NewCubeCode) ? $"CUBE_{CurrentDocument.Cubes.Count + 1}" : NewCubeCode.Trim();
        _session.ExecuteEdit($"新增多维立方体 {code}", doc =>
        {
            doc.Cubes.Add(new MultidimensionalCube
            {
                Name = name,
                Code = code,
                FactTableId = factId,
                DimensionTableIds = dims,
                Measures = ["COUNT(*) AS RowCount"]
            });
        });
        NewCubeName = string.Empty;
        NewCubeCode = string.Empty;
        StatusMessage = $"已创建多维立方体“{name}”({code})。";
    }

    /// <summary>删除指定多维立方体。</summary>
    [RelayCommand]
    private void RemoveMultidimensionalCube(MultidimensionalCube? cube)
    {
        if (cube is null || !TryBeginModelEdit("删除多维立方体")) return;
        _session.ExecuteEdit($"删除多维立方体 {cube.Code}", doc => doc.Cubes.RemoveAll(c => c.Id == cube.Id));
    }

    /// <summary>将选中的企业级 DBMS .xdb 预设配置载入当前模型并切换对应方言。</summary>
    [RelayCommand]
    private void ApplyBuiltinDbmsPreset()
    {
        if (SelectedBuiltinDbmsPreset is not { } preset || !TryBeginModelEdit("应用 .xdb DBMS 预设")) return;
        try
        {
            _session.ExecuteEdit($"载入 DBMS 预设 {preset.Name}", doc =>
            {
                PhysicalDatabaseTarget.Change(doc, preset.Dialect);
                doc.DbmsProfiles.RemoveAll(p => p.Dialect == preset.Dialect);
                doc.DbmsProfiles.Add(preset.Clone());
            });
        }
        catch (InvalidOperationException error)
        {
            StatusMessage = error.Message;
            return;
        }
        StatusMessage = $"已应用 DBMS 资源配置：{preset.Name}。";
    }

    /// <summary>按输入的对象代码或 GUID 执行跨文档外部快捷方式解析并跳转。</summary>
    [RelayCommand]
    private void ExecuteExternalShortcutJump() => JumpToExternalShortcut(ExternalShortcutLookupInput);

    /// <summary>刷新同义词、权限授予与多维立方体集合投影。</summary>
    private void RefreshEnterpriseExtraCollections()
    {
        ModelDocument doc = _session.Document;
        SyncCollection(Synonyms, doc.Synonyms);
        SyncCollection(Grants, doc.Grants);
        SyncCollection(Cubes, doc.Cubes);
        if (SelectedBuiltinDbmsPreset?.Dialect != doc.TargetDialect)
        {
            var active = doc.DbmsProfiles.FirstOrDefault(p => p.Dialect == doc.TargetDialect);
            SelectedBuiltinDbmsPreset = BuiltinDbmsPresets.FirstOrDefault(p => p.Id == active?.Id)
                ?? BuiltinDbmsPresets.FirstOrDefault(p => p.Dialect == doc.TargetDialect);
        }
    }
}
