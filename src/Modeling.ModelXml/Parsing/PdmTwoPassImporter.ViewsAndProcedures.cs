using System.Xml.Linq;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;

namespace Modeling.ModelXml.Parsing;

public sealed partial class PdmTwoPassImporter
{
    /// <summary>读取包内或模型根下的视图与过程。完整过程模板随原 XML 往返，包括 DBMS 宏。</summary>
    private static void CollectViewsAndProcedures(XElement scope, ModelDocument document, string? packageId,
        IReadOnlyDictionary<string, string> owners)
    {
        XNamespace a = PdmXmlNamespaces.AttributeNs, o = PdmXmlNamespaces.ObjectNs, c = PdmXmlNamespaces.CollectionNs;
        string Owner(XElement e) => e.Element(c + "Owner")?.Elements().FirstOrDefault()?.Attribute("Ref")?.Value is { } id
            ? owners.GetValueOrDefault(id, "") : "";
        string Id(XElement e) => e.Element(a + "ObjectID")?.Value ?? e.Attribute("Id")!.Value;
        foreach (var view in scope.Element(c + "Views")?.Elements(o + "View").Where(e => e.Attribute("Id") != null) ?? [])
        {
            document.Views.Add(new DatabaseView
            {
                Id = Id(view), PackageId = packageId, Schema = Owner(view),
                DisplayName = view.Element(a + "Name")?.Value ?? "", Code = view.Element(a + "Code")?.Value ?? "",
                Comment = view.Element(a + "Comment")?.Value ?? "", SqlQuery = view.Element(a + "View.SQLQuery")?.Value ?? ""
            });
        }
        foreach (var procedure in scope.Element(c + "Procedures")?.Elements(o + "Procedure").Where(e => e.Attribute("Id") != null) ?? [])
        {
            document.StoredProcedures.Add(new StoredProcedure
            {
                Id = Id(procedure), PackageId = packageId, Schema = Owner(procedure),
                Name = procedure.Element(a + "Code")?.Value ?? procedure.Element(a + "Name")?.Value ?? "",
                NativeDisplayName = procedure.Element(a + "Name")?.Value, BodySql = "",
                Comment = procedure.Element(a + "Comment")?.Value ?? "", NativeDefinition = procedure.Element(a + "Definition")?.Value ?? ""
            });
        }
    }
}
