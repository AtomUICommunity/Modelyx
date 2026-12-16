using System.Xml.Linq;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Domain.DataMovement;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Shared;

namespace Modeling.ModelXml.Parsing;

/// <summary>读取与写回 的 ILM_MODEL_XML 数据移动模型，区分模型连接、步骤数据流和任务控制流。</summary>
public static partial class DmmNativeFormat
{
    internal static readonly XNamespace A = PdmXmlNamespaces.AttributeNs, C = PdmXmlNamespaces.CollectionNs, O = PdmXmlNamespaces.ObjectNs;
    /// <summary>已核对原生对象集合的业务类型；未知类型仍随原始文档传递。</summary>
    internal static readonly Dictionary<string, string> NodeCollections = new(StringComparer.Ordinal)
    {
        ["Package"]="Packages", ["Database"]="Databases", ["Server"]="Servers", ["XMLDocument"]="XMLDocuments",
        ["BusinessProcess"]="BusinessProcesses", ["TransformationProcess"]="TransformationProcesses", ["ReplicationProcess"]="ReplicationProcesses",
        ["DataTransformationTask"]="DataTransformationTasks", ["TransformationControlFlow"]="TransformationControlFlows",
        ["DatabaseInput"]="DatabaseInputs", ["DatabaseOutput"]="DatabaseOutputs", ["XMLInput"]="XMLInputs", ["WebServiceInput"]="WebServiceInputs",
        ["DataProjection"]="DataProjections", ["DataFilter"]="DataFilters", ["DataSort"]="DataSorts", ["DataUnion"]="DataUnions", ["ScriptExecution"]="ScriptExecutions",
        ["TransformationStart"]="TransformationStarts", ["TransformationEnd"]="TransformationEnds", ["TransformationTaskExecution"]="TransformationTaskExecutions"
    };
    internal static readonly Dictionary<string, string> DiagramCollections = new(StringComparer.Ordinal)
    {
        ["DataMovementDiagram"]="DataMovementDiagrams", ["TransformationDiagram"]="DataTransformationTask.DataTransformationDiagrams",
        ["TransformationControlFlowDiagram"]="TfdDiagrams"
    };
    internal static bool IsFlow(string type) => type is "DataConnection" or "DataFlow" or "ControlFlow";
    internal static string? Value(XElement e, string field) => e.Element(A + field)?.Value;
    internal static string Stable(XElement e) => Value(e, "AtomPD.Id") ?? Value(e, "ObjectID") ?? (string)e.Attribute("Id")!;
    internal static bool Defined(XElement e) => e.Name.Namespace == O && e.Attribute("Id") != null;

    /// <summary>按命名空间和文件内 Id 先建立索引，再还原模型对象、字段映射、端点及每张图纸的实例。</summary>
    public static PdmImportResult Read(XElement model, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(model);
        var xml = model.Document ?? Wrap(new XElement(model));
        var doc = new ModelDocument { Id = Stable(model), DisplayName = Value(model, "Name") ?? Path.GetFileNameWithoutExtension(sourceName),
            Kind = ModelKind.DataMovement, NativeModelXml = WithDeclaration(xml) };
        var result = new PdmImportResult { Document = doc };
        var definitions = model.DescendantsAndSelf().Where(Defined).ToDictionary(e => (string)e.Attribute("Id")!, StringComparer.Ordinal);
        var nodes = definitions.Values.Where(e => NodeCollections.ContainsKey(e.Name.LocalName) &&
            !e.Ancestors(O + "ExtendedModelDefinition").Any()).ToArray();
        var nodeSet = nodes.ToHashSet();
        string? Owner(XElement e) => e.Ancestors().FirstOrDefault(nodeSet.Contains) is { } parent ? Stable(parent) : null;
        foreach (var e in nodes)
        {
            string type = e.Name.LocalName;
            var node = new DmmNode { Id = Stable(e), NativeType = type, ParentId = Owner(e), Name = Value(e,"Name") ?? "",
                Code = Value(e,"Code") ?? "", NodeKind = Value(e,"AtomPD.NodeKind") ?? type,
                TransformationRule = Value(e, RuleField(type)) ?? "" };
            foreach (var column in Members(e, "Columns", definitions).Where(c => c.Name == O + "DataStructureColumn"))
                node.Columns.Add(new DmmColumn { Id = Stable(column), Name = Value(column, "Name") ?? "", Code = Value(column, "Code") ?? "",
                    DataType = Value(column,"DataType"), Length = Value(column,"Length"), IsMandatory = Value(column,"DataStructureColumn.Mandatory") == "1",
                    SourceExpression = Value(column,"SourceExpression"), SourceObjectIds = Members(column,"SourceObjects",definitions).Select(Stable).ToList(),
                    TargetObjectIds = Members(column,"TargetObjects",definitions).Select(Stable).ToList() });
            doc.DmmNodes.Add(node);
        }
        foreach (var e in definitions.Values.Where(e => IsFlow(e.Name.LocalName)))
        {
            // ILM 文件以 Object2 记录起点、Object1 记录终点。WO/RO 单独表明读写用途，不能据此调换图符端点。
            var from = Members(e,"Object2",definitions).FirstOrDefault();
            var to = Members(e,"Object1",definitions).FirstOrDefault();
            if (from == null || to == null || !nodeSet.Contains(from) || !nodeSet.Contains(to))
            {
                result.Diagnostics.Add(new ModelDiagnostic("DMM202", DiagnosticSeverity.Warning, $"数据移动关系 {e.Name.LocalName} 存在未解析的业务端点，原始关系已保留。", Stable(e), sourceName));
                continue;
            }
            if (Value(e,"AtomPD.ReverseEndpoints") == "1") (from,to) = (to,from);
            doc.DmmFlows.Add(new DmmFlow { Id = Stable(e), ParentId = Owner(e), NativeType = e.Name.LocalName,
                SourceNodeId = Stable(from), TargetNodeId = Stable(to), Label = Value(e,"Name") ?? "", Code = Value(e,"Code") ?? "",
                AccessType = Value(e,"DataConnection.AccessType") });
        }
        var drawable = doc.DmmNodes.ToDictionary(n => n.Id);
        var flows = doc.DmmFlows.ToDictionary(f => f.Id);
        foreach (var e in definitions.Values.Where(e => DiagramCollections.ContainsKey(e.Name.LocalName)))
            doc.Diagrams.Add(ReadDiagram(e, Owner(e), definitions, drawable, flows, result, sourceName));
        doc.DefaultDiagramId = Members(model,"DefaultDiagram",definitions).Select(Stable).FirstOrDefault();
        result.ImportedColumnCount = doc.DmmNodes.Sum(n => n.Columns.Count);
        result.ImportedDiagramCount = doc.Diagrams.Count;
        result.ImportedSymbolCount = doc.Diagrams.Sum(d => d.TotalNodeCount + d.EdgeSymbols.Count + d.NoteLinks.Count);
        var retained = definitions.Values.Where(e => !nodeSet.Contains(e) && !IsFlow(e.Name.LocalName) && !DiagramCollections.ContainsKey(e.Name.LocalName)
            && e.Name.LocalName is not ("Model" or "DataStructureColumn") && !e.Name.LocalName.EndsWith("Symbol", StringComparison.Ordinal)
            && !e.Ancestors(O + "ExtendedModelDefinition").Any()).Select(e => e.Name.LocalName).Distinct().Order().ToArray();
        if (retained.Length > 0)
            result.Diagnostics.Add(new ModelDiagnostic("DMM201", DiagnosticSeverity.Info,
                "下列扩展对象保存在 DMM 文档中，尚无独立的可视编辑器：" + string.Join("、", retained), location: sourceName));
        return result;
    }

    /// <summary>读取集合中的内联定义或前向引用，两者使用相同的稳定对象标识。</summary>
    internal static IEnumerable<XElement> Members(XElement e, string collection, Dictionary<string,XElement> definitions) =>
        e.Element(C + collection)?.Elements().Where(m => m.Name.Namespace == O)
            .Select(m => PdmXmlNamespaces.GetReferenceId(m) is { } id ? definitions.GetValueOrDefault(id) : null).OfType<XElement>() ?? [];

    /// <summary>筛选条件和脚本使用产品原有属性；普通步骤的工作台说明使用独立扩展属性。</summary>
    internal static string RuleField(string type) => type switch { "DataFilter" => "DataFilter.Criteria", "ScriptExecution" => "ScriptExecution.Script", _ => "AtomPD.TransformationRule" };

    /// <summary>包裹片段或全新模型为源文件 DMM 所要求的根节点和处理指令。</summary>
    internal static XDocument Wrap(XElement model) => new(new XDeclaration("1.0", "utf-8", null),
        new XProcessingInstruction("PowerDesigner", "signature=\"ILM_MODEL_XML\" Type=\"{3F78E634-A98C-4FB7-994C-DD5DE09F2C44}\" version=\"16.6.6.5643\""),
        new XElement("Model", new XAttribute(XNamespace.Xmlns+"a", A), new XAttribute(XNamespace.Xmlns+"c", C), new XAttribute(XNamespace.Xmlns+"o", O),
            new XElement(O+"RootObject", new XAttribute("Id","o1"), new XElement(C+"Children", model))));

    /// <summary>包括源文档声明、处理指令与模型之外的批注。</summary>
    internal static string WithDeclaration(XDocument source) => (source.Declaration == null ? "" : source.Declaration + Environment.NewLine) + source.ToString(SaveOptions.DisableFormatting);

    /// <summary>以原文件为底稿，按稳定标识同步编辑结果并输出原生 DMM XML。</summary>
    public static string Write(ModelDocument document) => new DmmNativeWriter(document).Write();
}
