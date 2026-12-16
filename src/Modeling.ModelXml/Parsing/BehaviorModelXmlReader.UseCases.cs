using System.Xml.Linq;
using Modeling.Domain.ObjectOriented;

namespace Modeling.ModelXml.Parsing;

internal sealed partial class BehaviorModelXmlReader
{
    private readonly Dictionary<string, string> _packageByObject = new(StringComparer.Ordinal);

    /// <summary>包的直属集合既可含定义也可含 Ref。按集合所有权建立索引，避免把图形中的内联定义另建一份。</summary>
    private void ReadObjectPackages()
    {
        foreach (var package in Of("Package"))
        {
            foreach (var collection in package.Elements().Where(e => e.Name.Namespace == C && e.Name.LocalName is
                "Packages" or "Classes" or "Interfaces" or "Enumerations" or "Actors" or "UseCases" or "Model.Objects" or "Activities" or "States" or "Starts" or "Ends" or "Components" or "Nodes" or
                "Dependencies" or "UseCaseAssociations" or "Associations" or "Realizations" or "Generalizations" or "Messages" or "Transitions" or "ActivityFlows" or "NodeAssociations" or
                "ClassDiagrams" or "UseCaseDiagrams" or "SequenceDiagrams" or "ActivityDiagrams" or "StatechartDiagrams" or "ComponentDiagrams" or "DeploymentDiagrams"))
                foreach (var member in collection.Elements().Where(e => e.Name.Namespace == O))
                    if (PdmXmlNamespaces.GetReferenceId(member) is { } id) _packageByObject[id] = Stable(package);
        }
        foreach (var e in Of("Package"))
            _doc.OomPackages.Add(new OomPackage { Id = Stable(e), Name = Name(e), Code = A(e, "Code") ?? Name(e), ParentId = PackageOf(e) });
    }

    private string? PackageOf(XElement element) => _packageByObject.GetValueOrDefault(XmlId(element))
        ?? element.Ancestors(O + "Package").Where(p => p.Attribute("Id") != null).Select(Stable).FirstOrDefault();

    /// <summary>源文件 include/extend 使用 Dependency 对象的 Stereotype，通信关联使用独立对象类型。</summary>
    private static OomRelationKind DependencyKind(XElement relation) => A(relation, "Stereotype")?.Trim('«', '»', '<', '>').ToLowerInvariant() switch
    {
        "include" => OomRelationKind.Include, "extend" => OomRelationKind.Extend, _ => OomRelationKind.Dependency
    };
}
