using Modeling.Domain.Documents;

namespace Modeling.Workbench.ViewModels;

public sealed partial class ExtendedObjectPropertiesViewModel
{
    /// <summary>组织与经理的选项来自文档里的相应原生对象。</summary>
    private static IEnumerable<ModelPropertyChoice> EamChoices(ModelDocument doc, string type, string current)
    {
        yield return new(null, "（无）");
        foreach (var n in doc.EamNodes.Where(n => n.Id != current && n.NativeType == type))
            yield return new(n.Id, n.Name);
    }

    /// <summary>沿经理或组织的父链检查闭环，允许正常修改已有多人多层层级。</summary>
    private static bool EamCycle(ModelDocument doc, string current, string? first, bool manager)
    {
        var seen = new HashSet<string> { current };
        var byId = doc.EamNodes.ToDictionary(n => n.Id);
        while (first != null && byId.TryGetValue(first, out var n))
        {
            if (!seen.Add(first)) return true;
            first = manager ? n.ManagerId : n.OwnerId;
        }
        return false;
    }
}
