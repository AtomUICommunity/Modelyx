using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Shared;

namespace Modeling.ModelXml.Parsing;

/// <summary>在建立目标文档前核验源文件 XML 签名、顶层定义及文件类型，避免误把其他模型读成空 PDM。</summary>
internal static partial class ModelXmlInput
{
    /// <summary>读取唯一的顶层模型定义，解析失败时提供包含源位置的诊断。</summary>
    /// <param name="content">源文件内容。</param>
    /// <param name="source">源文件名，用于证实格式和生成诊断。</param>
    /// <param name="kind">成功时识别的模型分类。</param>
    /// <param name="error">无法继续导入时的诊断。</param>
    /// <returns>经过结构检查的模型定义，失败返回空。</returns>
    internal static XElement? Read(string content, string source, out ModelKind kind, out ModelDiagnostic? error)
    {
        kind = ModelKind.Physical;
        error = null;
        if (string.IsNullOrWhiteSpace(content))
        {
            error = new("PDM000", DiagnosticSeverity.Error, "模型文件为空。", location: source);
            return null;
        }

        XDocument xml;
        try
        {
            xml = XDocument.Parse(content, LoadOptions.SetLineInfo);
        }
        catch (XmlException ex)
        {
            error = new("PDM001", DiagnosticSeverity.Error, $"无法读取模型 XML：{ex.Message}",
                location: $"{source}:{ex.LineNumber}:{ex.LinePosition}", suggestion: "请选择完整的 XML 格式模型文件。");
            return null;
        }

        XNamespace o = PdmXmlNamespaces.ObjectNs;
        XNamespace c = PdmXmlNamespaces.CollectionNs;
        // 安装文件使用 RootObject/Children 壳，旧版独立 XML 也可把 Model 直接置于根容器。
        XElement? root = xml.Root;
        XElement? container = root?.Element(o + "RootObject")?.Element(c + "Children") ?? root;
        XElement[] models = container?.Elements().Where(e => (e.Name == o + "Project" || e.Name == o + "Model")
            && e.Attribute("Ref") is null).Take(2).ToArray() ?? [];
        if (root?.Name != "Model" || models.Length != 1)
        {
            error = new("PDM002", DiagnosticSeverity.Error, "文件中未找到唯一的顶层模型或项目定义。",
                location: source, suggestion: "请确认文件为有效的 XML 模型格式。");
            return null;
        }
        XElement model = models[0];
        string extension = Path.GetExtension(source).ToLowerInvariant();
        string? signature = HeaderValue(xml, "signature");
        string? format = signature?.ToUpperInvariant() switch
        {
            "PDM_DATA_MODEL_XML" => ".pdm",
            "CDM_DATA_MODEL_XML" => ".cdm",
            "LDM_DATA_MODEL_XML" => ".ldm",
            "BPM_MODEL_XML" => ".bpm",
            "CLD_OBJECT_MODEL" => ".oom",
            "PRJ_MODEL_XML" => ".prj",
            "XSM_MODEL" => ".xsm",
            "EAM_MODEL_XML" => ".eam",
            "RQM_MODEL_XML" => ".rqm",
            "ILM_MODEL_XML" => ".dmm",
            null => null,
            _ => signature
        };

        // 没有签名时优先采用彼此可区分的实际集合；Entities 同时存在于 CDM 和 LDM。
        if (format is null)
        {
            var collections = model.Elements().Where(e => e.Name.Namespace == c).Select(e => e.Name.LocalName).ToHashSet();
            if (model.Name == o + "Project" || collections.Contains("ModelsAndFiles")) format = ".prj";
            else if (collections.Overlaps(["ConceptualDiagrams", "DataItems"])) format = ".cdm";
            else if (collections.Contains("LogicalDiagrams")) format = ".ldm";
            else if (collections.Overlaps(["Tables", "PhysicalDiagrams", "DBMS", "References"])) format = ".pdm";
            else if (collections.Contains("Entities")) format = extension == ".cdm" ? ".cdm" : ".ldm";
            else if (collections.Overlaps(["XsmDiagrams", "SchemaLanguage"])) format = ".xsm";
            else if (collections.Overlaps(["Requirements", "DocumentViews", "TraceabilityMatrixViews"])) format = ".rqm";
            else if (collections.Overlaps(["DataMovementDiagrams", "TransformationProcesses"])) format = ".dmm";
            else if (collections.Overlaps(["ArchitectureAreas", "ProcessMapDiagrams", "ApplicationArchitectureDiagrams", "BusinessCommunicationDiagrams"])) format = ".eam";
            else if (collections.Overlaps(["Processes", "BusinessProcessDiagrams", "ProcessDiagrams", "OrganizationUnits"])) format = ".bpm";
            else if (collections.Overlaps(["Classes", "Interfaces", "ClassDiagrams", "Actors", "UseCases", "UseCaseDiagrams"])) format = ".oom";
            else if (extension is ".pdm" or ".cdm" or ".ldm" or ".prj" or ".bpm" or ".oom" or ".xsm" or ".eam" or ".rqm" or ".dmm"
                && (!string.IsNullOrWhiteSpace(PdmXmlNamespaces.GetAttributeText(model, "Name")) || collections.Contains("Packages")))
                format = extension;
        }
        if (format is not (".prj" or ".cdm" or ".ldm" or ".pdm" or ".bpm" or ".oom" or ".xsm" or ".eam" or ".rqm" or ".dmm"))
        {
            error = new("PDM003", DiagnosticSeverity.Error, $"无法导入此模型类型（{format ?? extension}）。",
                location: source, suggestion: "可打开 XML 格式的 PDM、CDM、LDM、BPM、OOM、PRJ、XSM、EAM、RQM 和 DMM。");
            return null;
        }
        if ((extension.Length > 0 && extension != ".xml" && extension != format)
            || (model.Name == o + "Project" && format != ".prj"))
        {
            error = new("PDM004", DiagnosticSeverity.Error, $"文件扩展名或顶层定义与识别出的 {format[1..].ToUpperInvariant()} 模型类型不符。",
                location: source, suggestion: $"请确认源文件，并使用 {format} 扩展名重新打开。");
            return null;
        }

        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (XElement element in model.DescendantsAndSelf().Where(e => e.Name.Namespace == o))
        {
            if (element.Attribute("Ref") is null && element.Attribute("Id") is null
                && (element.Name.LocalName is "Table" or "Column" or "Entity" or "DataItem" or "ModelDocument" or "Reference" or "Key"
                    || format == ".bpm" && element.Name.LocalName is ("Process" or "OrganizationUnit" or "ProcessStart" or "ProcessEnd"
                        or "Decision" or "Synchronization" or "Resource" or "Flow" or "ResourceFlow" or "BusinessProcessDiagram")
                    || format == ".oom" && element.Name.LocalName is ("Class" or "Interface" or "Enumeration" or "Attribute" or "Operation"
                        or "Parameter" or "Association" or "Generalization" or "Realization" or "Dependency" or "ClassDiagram"
                        or "Actor" or "UseCase" or "UseCaseAssociation" or "UseCaseDiagram")))
            {
                error = new("PDM005", DiagnosticSeverity.Error, $"对象 {element.Name.LocalName} 缺少 XML Id，无法保留对象或建立引用。",
                    location: PdmXmlNamespaces.FormatLineLocation(element, source), suggestion: "请修复源文件的对象标识后重新打开。");
                return null;
            }
            if (element.Attribute("Id") is { } id && (!ids.Add(id.Value) || string.IsNullOrWhiteSpace(id.Value)))
            {
                error = new("PDM005", DiagnosticSeverity.Error, $"对象定义的 XML Id 为空或重复（{id.Value}）。",
                    location: PdmXmlNamespaces.FormatLineLocation(element, source), suggestion: "请修正源文件的对象标识，再重新打开。");
                return null;
            }
        }
        kind = KindForExtension(format);
        return model;
    }

    /// <summary>工程引用与独立文件按相同扩展名识别模型，未识别的旧记录沿用领域默认类型。</summary>
    /// <param name="extension">带点的小写扩展名。</param>
    /// <returns>与文件签名相对应的领域模型类型。</returns>
    internal static ModelKind KindForExtension(string extension) => extension switch
    {
        ".prj" => ModelKind.Project, ".cdm" => ModelKind.Conceptual, ".ldm" => ModelKind.Logical,
        ".bpm" => ModelKind.BusinessProcess, ".oom" => ModelKind.ObjectOriented, ".xsm" => ModelKind.XmlSchema,
        ".eam" => ModelKind.EnterpriseArchitecture, ".rqm" => ModelKind.Requirements, ".dmm" => ModelKind.DataMovement, _ => ModelKind.Physical
    };

    /// <summary>从 PowerDesigner 处理指令读取指定属性。</summary>
    internal static string? HeaderValue(XDocument xml, string name)
    {
        var header = xml.Nodes().OfType<XProcessingInstruction>()
            .FirstOrDefault(pi => pi.Target.Equals("PowerDesigner", StringComparison.OrdinalIgnoreCase));
        return header is null ? null : HeaderAttributes().Matches(header.Data)
            .FirstOrDefault(m => m.Groups[1].Value.Equals(name, StringComparison.OrdinalIgnoreCase))?.Groups["value"].Value;
    }

    /// <summary>按带引号的整个属性解析处理指令，防止说明字段中的文字被误认成模型签名。</summary>
    /// <returns>可处理单双引号和跨行值的属性匹配器。</returns>
    [GeneratedRegex("""([\w.-]+)\s*=\s*(?:"(?<value>[^"]*)"|'(?<value>[^']*)')""")]
    private static partial Regex HeaderAttributes();
}
