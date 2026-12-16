using System.Xml.Linq;
using Modeling.Domain.Diagrams;

namespace Modeling.ModelXml.Parsing;

/// <summary>通过图纸内的 XML 处理指令保存 AtomPD 的按图记法，避免覆盖原文件的模型级 Notation 选项。</summary>
internal static class ErRelationshipNotationXml
{
    private const string Target = "AtomPD-RelationshipNotation";
    private const string RoutingTarget = "AtomPD-RelationshipRouting";

    /// <summary>读取本图纸的显示偏好。源文件图纸没有 AtomPD 处理指令时采用默认乌鸦脚记法。</summary>
    /// <param name="diagram">正在导入的 ER 图纸元素。</param>
    internal static DiagramDisplayPreferences Read(XElement diagram)
    {
        var settings = diagram.Nodes().OfType<XProcessingInstruction>();
        var notation = settings.FirstOrDefault(p => p.Target == Target)?.Data;
        return new DiagramDisplayPreferences
        {
            LineRoutingStyle = settings.Any(p => p.Target == RoutingTarget && p.Data == "Direct") ? "Direct" : "Orthogonal",
            RelationshipNotation = notation == nameof(RelationshipNotation.Arrow) ? RelationshipNotation.Arrow : RelationshipNotation.CrowFoot
        };
    }

    /// <summary>仅在需要恢复非默认记法时写入私有处理指令。</summary>
    /// <param name="element">正在导出的图纸元素。</param>
    /// <param name="diagram">提供当前图纸显示偏好的领域对象。</param>
    internal static void Write(XElement element, Diagram diagram)
    {
        if (diagram.DisplayPreferences?.RelationshipNotation == RelationshipNotation.Arrow)
            element.Add(new XProcessingInstruction(Target, nameof(RelationshipNotation.Arrow)));
        if (diagram.DisplayPreferences?.LineRoutingStyle == "Direct")
            element.Add(new XProcessingInstruction(RoutingTarget, "Direct"));
    }
}
