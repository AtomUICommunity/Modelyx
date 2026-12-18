using Modeling.Domain.Conceptual;

namespace Modeling.Application.Sessions;

public sealed partial class DocumentSession
{
    /// <summary>画布排序只移动实体内的绑定，保留共享数据项和标识符。</summary>
    public bool MoveConceptualAttribute(string entityId, string attributeId, string targetId)
    {
        var attributes = Document.FindConceptualEntity(entityId)?.Attributes;
        if (attributes == null) return false;
        int from = attributes.FindIndex(a => a.Id == attributeId);
        int to = attributes.FindIndex(a => a.Id == targetId);
        if (from < 0 || to < 0 || from == to) return false;
        ExecuteEdit("调整概念属性顺序", doc =>
        {
            var rows = doc.FindConceptualEntity(entityId)!.Attributes;
            var moved = rows[from];
            rows.RemoveAt(from);
            rows.Insert(to, moved);
        });
        return true;
    }

    /// <summary>一次提交概念实体及所编辑的数据项。移除属性只解除该实体的绑定。</summary>
    public void ApplyConceptualEntityProperties(ConceptualEntity revised, IReadOnlyList<DataItem> dataItems)
    {
        ExecuteEdit($"编辑概念实体 {revised.Code}", doc =>
        {
            var entity = doc.FindConceptualEntity(revised.Id) ?? throw new InvalidOperationException("概念实体已删除。");
            if (string.IsNullOrWhiteSpace(revised.DisplayName) || string.IsNullOrWhiteSpace(revised.Code))
                throw new InvalidOperationException("实体名称和代码不能为空。");
            if (doc.ConceptualEntities.Any(e => e.Id != entity.Id && string.Equals(e.Code, revised.Code, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"实体代码“{revised.Code}”重复。");

            var bindings = new HashSet<string>();
            var attributeIds = new HashSet<string>();
            foreach (var attribute in revised.Attributes)
                if (!attributeIds.Add(attribute.Id) || !bindings.Add(attribute.DataItemId))
                    throw new InvalidOperationException("同一概念实体不能重复绑定属性或数据项。");

            var changedCodes = new HashSet<string>();
            foreach (var item in dataItems)
            {
                if (!bindings.Contains(item.Id)) throw new InvalidOperationException("数据项未绑定到当前实体。");
                int index = doc.DataItems.FindIndex(i => i.Id == item.Id);
                if (index < 0) doc.DataItems.Add(item.Clone());
                else
                {
                    if (!string.Equals(doc.DataItems[index].Code, item.Code, StringComparison.OrdinalIgnoreCase))
                        changedCodes.Add(item.Id);
                    doc.DataItems[index] = item.Clone();
                }
            }
            entity.Code = revised.Code;
            entity.DisplayName = revised.DisplayName;
            entity.Comment = revised.Comment;
            entity.Generated = revised.Generated;
            entity.Attributes = revised.Attributes.Select(a => a.Clone()).ToList();
            foreach (var attribute in entity.Attributes)
            {
                if (doc.FindDataItem(attribute.DataItemId) is null) throw new InvalidOperationException("属性引用的数据项不存在。");
                if (attribute.IsPrimaryIdentifier) attribute.IsMandatory = true;
            }
            foreach (var owner in doc.ConceptualEntities.Where(e => e.Id == entity.Id || e.Attributes.Any(a => changedCodes.Contains(a.DataItemId))))
            {
                var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var attribute in owner.Attributes)
                {
                    var item = doc.FindDataItem(attribute.DataItemId);
                    if (item is not null && !codes.Add(item.Code))
                        throw new InvalidOperationException($"实体“{owner.DisplayName}”中的属性代码“{item.Code}”重复。");
                }
            }
        });
    }
}
