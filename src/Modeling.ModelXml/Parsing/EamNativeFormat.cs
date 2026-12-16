using System.Xml.Linq;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.EnterpriseArchitecture;
using Modeling.Domain.Shared;

namespace Modeling.ModelXml.Parsing;

/// <summary>读取并回写 企业架构模型。建模数据与原生扩展、图形显示设置分别保留。</summary>
public static partial class EamNativeFormat
{
    private static readonly XNamespace O = PdmXmlNamespaces.ObjectNs, C = PdmXmlNamespaces.CollectionNs, A = PdmXmlNamespaces.AttributeNs;

    /// <summary>源文件类型与所在层。保留元类以区分功能、流程组、应用和部署实例。</summary>
    private static readonly Dictionary<string, EamLayerKind> Nodes = CreateNodeTypes();
    private static readonly HashSet<string> Links = ["BusinessFlow", "ApplicationLink", "InfrastructureLink", "ExtendedDependency", "RoleAssociation", "Impact", "Fulfillment"];
    private static readonly HashSet<string> Diagrams = ["ProcessMapDiagram", "TechnologyInfrastructureDiagram", "OrganizationChartDiagram",
        "ApplicationArchitectureDiagram", "CityPlanningDiagram", "BusinessCommunicationDiagram", "ServiceOrientedDiagram", "TimelineDiagram"];

    private static Dictionary<string, EamLayerKind> CreateNodeTypes()
    {
        Dictionary<string, EamLayerKind> types = new(StringComparer.Ordinal);
        Add(EamLayerKind.Business, "OrganizationUnit", "Role", "Person", "Site", "BusinessCapability", "BusinessService",
            "Process", "ProcessGroup", "Goal", "Project", "Program", "ArchitectureArea", "Package", "Organization", "BusinessRule", "Shortcut");
        Add(EamLayerKind.Application, "EnterpriseApplication", "System", "Component", "ApplicationService", "ExtendedObject");
        Add(EamLayerKind.Technology, "DeploymentInstance", "HardwareServer", "SoftwareServer", "Workstation", "MobileDevice", "NetworkNode", "Network");
        Add(EamLayerKind.Data, "Database", "ETLJob");
        return types;
        void Add(EamLayerKind layer, params string[] names)
        {
            foreach (var type in names) types.Add(type, layer);
        }
    }

    private static string? Value(XElement item, string key) => item.Element(A + key)?.Value;
    private static string Stable(XElement item) => Value(item, "AtomPD.Id") ?? Value(item, "ObjectID") ?? (string)item.Attribute("Id")!;
    private static bool Definition(XElement item) => item.Name.Namespace == O && item.Attribute("Id") != null;
    private static string? LocalId(XElement? item) => PdmXmlNamespaces.GetReferenceId(item);
    private static bool IsNode(XElement item) => Nodes.ContainsKey(item.Name.LocalName)
        && (item.Name != O + "Shortcut" || item.Parent?.Name == C + "ExternalObjects" || item.Parent?.Name == C + "Shortcuts");

    /// <summary>从两个端点或由拥有者和单一目标角色构成的关系中提取其原生目标角色。</summary>
    private static string? OwnerTarget(string type) => type switch
    {
        "Impact" => "EnterpriseAsset", "Fulfillment" => "Goal", "RoleAssociation" => "RolePlayer", _ => null
    };

    /// <summary>还原建模对象、组织归属、不同类别的连接与每张图上独立的几何。</summary>
    public static PdmImportResult Read(XElement model, string sourceName)
    {
        var raw = model.Document ?? new XDocument(new XElement(model));
        var doc = new ModelDocument
        {
            Kind = ModelKind.EnterpriseArchitecture, DisplayName = Value(model, "Name") ?? Path.GetFileNameWithoutExtension(sourceName),
            Id = Stable(model), NativeModelXml = raw.ToString(SaveOptions.DisableFormatting)
        };
        var result = new PdmImportResult { Document = doc };
        var definitions = model.DescendantsAndSelf().Where(Definition).ToDictionary(e => (string)e.Attribute("Id")!);
        XElement? Resolve(XElement? member) => LocalId(member) is { } id ? definitions.GetValueOrDefault(id) : null;
        XElement? Role(XElement item, string name) => Resolve(item.Element(C + name)?.Elements().FirstOrDefault());
        var unitMembership = new Dictionary<string, string>();
        foreach (var unit in definitions.Values.Where(e => e.Name == O + "OrganizationUnit"))
            foreach (var member in unit.Element(C + "OrganizationUnit.People")?.Elements() ?? [])
                if (Resolve(member) is { } person) unitMembership[Stable(person)] = Stable(unit);

        foreach (var e in definitions.Values.Where(IsNode))
        {
            var type = e.Name.LocalName;
            var owner = e.Parent?.Parent;
            var layer = Enum.TryParse<EamLayerKind>(Value(e, "AtomPD.Layer"), out var custom) && Enum.IsDefined(custom) ? custom : Nodes[type];
            doc.EamNodes.Add(new EamNode
            {
                Id = Stable(e), Name = Value(e, "Name") ?? "", Code = Value(e, "Code") ?? "",
                NativeType = type, Layer = layer, OwnerId = owner != null && IsNode(owner) ? Stable(owner) : null,
                Stereotype = Value(e, "Stereotype") ?? "", Description = Value(e, "Comment") ?? Value(e, "Description") ?? "",
                ManagerId = Role(e, "Person.Manager") is { } manager ? Stable(manager) : null,
                OrganizationUnitId = unitMembership.GetValueOrDefault(Stable(e))
            });
        }

        foreach (var e in definitions.Values.Where(e => Links.Contains(e.Name.LocalName)))
        {
            var type = e.Name.LocalName;
            var role = OwnerTarget(type);
            var source = role == null ? Role(e, "Object1") : e.Parent?.Parent;
            var target = Role(e, role ?? "Object2");
            if (source == null || target == null || !IsNode(source) || !IsNode(target))
            {
                result.Diagnostics.Add(new("EAM201", DiagnosticSeverity.Warning, $"架构连接 {type} 的端点未能解析，原生定义已保留。",
                    Stable(e), PdmXmlNamespaces.FormatLineLocation(e, sourceName)));
                continue;
            }
            doc.EamLinks.Add(new EamLink { Id = Stable(e), Name = Value(e, "Name") ?? "", Code = Value(e, "Code") ?? "",
                NativeType = type, LinkType = Value(e, "AtomPD.LinkType") ?? type,
                SourceNodeId = Stable(source), TargetNodeId = Stable(target) });
        }

        var relationById = doc.EamLinks.ToDictionary(l => l.Id);
        foreach (var e in definitions.Values.Where(e => Diagrams.Contains(e.Name.LocalName)))
        {
            var diagram = new Diagram { Id = Stable(e), Name = Value(e, "Name") ?? "", Kind = DiagramKind.EnterpriseArchitecture,
                NativeDiagramType = e.Name.LocalName, Description = Value(e, "Comment") ?? "", PageSetup = PdmDiagramPageSetupReader.Read(e),
                PackageId = e.Parent?.Parent is { } parent && IsNode(parent) ? Stable(parent) : null };
            doc.Diagrams.Add(diagram);
            var seen = new HashSet<string>();
            void Members(XElement? collection, string? parentSymbol)
            {
                foreach (var member in collection?.Elements() ?? [])
                {
                    if (Resolve(member) is not { } symbol || !seen.Add(Stable(symbol))) continue;
                    var target = Role(symbol, "Object");
                    if (target != null && (IsNode(target) || Diagrams.Contains(target.Name.LocalName)))
                    {
                        var (x, y, width, height) = PdmTwoPassImporter.ParsePdmRect(Value(symbol, "Rect"), diagram.NodeSymbols.Count, 0);
                        diagram.NodeSymbols.Add(new DiagramNodeSymbol { Id = Stable(symbol), ModelObjectId = Stable(target),
                            Kind = DiagramSymbolKind.EamNode, NativeSymbolType = symbol.Name.LocalName, ParentSymbolId = parentSymbol,
                            X = x, Y = y, Width = width, Height = height, AccentColor = Color(symbol) });
                    }
                    else if (target != null && relationById.TryGetValue(Stable(target), out var link)
                        && Role(symbol, "SourceSymbol") is { } from && Role(symbol, "DestinationSymbol") is { } to)
                        diagram.EdgeSymbols.Add(new DiagramEdgeSymbol { Id = Stable(symbol), ModelRelationId = link.Id,
                            SourceNodeSymbolId = Stable(from), TargetNodeSymbolId = Stable(to), ParentSymbolId = parentSymbol,
                            NativeSymbolType = symbol.Name.LocalName, StyleKind = link.LinkType, Label = link.Name,
                            BendPoints = PdmTwoPassImporter.ReadReferenceBendPoints(symbol, 60, 60) });
                    Members(symbol.Element(C + "SubSymbols"), Stable(symbol));
                }
            }
            Members(e.Element(C + "Symbols"), null);
        }
        if (Role(model, "DefaultDiagram") is { } preferred) doc.DefaultDiagramId = Stable(preferred);
        var first = doc.Diagrams.FirstOrDefault(d => d.Id == doc.DefaultDiagramId);
        if (first != null) { doc.Diagrams.Remove(first); doc.Diagrams.Insert(0, first); }
        result.ImportedDiagramCount = doc.Diagrams.Count;
        result.ImportedSymbolCount = doc.Diagrams.Sum(d => d.NodeSymbols.Count + d.EdgeSymbols.Count);
        return result;
    }

    /// <summary>源文件使用 COLORREF 的低位红色字节。</summary>
    private static string? Color(XElement item) => int.TryParse(Value(item, "FillColor"), out int value) && value is >= 0 and <= 0xffffff
        ? $"#{value & 255:X2}{(value >> 8) & 255:X2}{(value >> 16) & 255:X2}" : null;
}
