using System.Xml.Linq;

namespace Modeling.ModelXml.Export;

internal sealed partial class BehaviorModelXmlWriter
{
    private readonly Dictionary<string, XElement> _packages = new(StringComparer.Ordinal);

    /// <summary>先建立全模型包定义再绑定父包，允许文件中的子包先于父包，支持不同父包下的同名包。</summary>
    private void WriteObjectPackages()
    {
        foreach (var p in _document.OomPackages) _packages[p.Id] = Definition("Package", p.Id, p.Name, p.Code);
        foreach (var p in _document.OomPackages)
        {
            var child = _packages[p.Id];
            var owner = PackageOwner(p.ParentId);
            if (owner.AncestorsAndSelf().Contains(child)) owner = _model;
            Append(owner, "Packages", child);
        }
    }

    private XElement PackageOwner(string? id) => id != null && _packages.TryGetValue(id, out var owner) ? owner : _model;
}
