using Modeling.Domain.Logical;

namespace Modeling.Application.Sessions;

/// <summary>逻辑实体共享属性定义。主标识、必填状态和关联仍属于各实体自己的属性。</summary>
public static class LogicalDefinitionReuse
{
    /// <summary>在提交草稿的同一撤销范围内建立或更新共享定义，歧义候选不自动合并。</summary>
    public static void Synchronize(LogicalEntity entity, LogicalEntity before, IEnumerable<LogicalEntity> entities, bool allow, IReadOnlyDictionary<string, string> explicitSources, bool uniqueCode)
    {
        static bool Primary(LogicalEntity owner, LogicalAttribute field) =>
            owner.Identifiers.Any(i => i.IsPrimary && i.AttributeIds.Contains(field.Id));
        var others = entities.Where(e => e.Id != entity.Id).ToList();
        var available = others.SelectMany(e => e.Attributes.Where(a => !Primary(e, a))).ToList();
        foreach (var field in entity.Attributes)
        {
            if (Primary(entity, field)) { field.SharedDefinitionId = null; continue; }
            if (explicitSources.TryGetValue(field.Id, out var sourceId))
            {
                var source = available.Single(a => a.Id == sourceId);
                field.SharedDefinitionId = source.SharedDefinitionId ??= Guid.NewGuid().ToString("N");
                CopyDefinition(field, source);
                foreach (var peer in available.Where(a => a.SharedDefinitionId == field.SharedDefinitionId))
                    CopyDefinition(field, peer);
            }
            else if (allow && before.Attributes.All(a => a.Id != field.Id))
            {
                var matches = available.Where(a => string.Equals(a.DisplayName, field.DisplayName, StringComparison.OrdinalIgnoreCase)
                    && a.DefaultValue == field.DefaultValue
                    && (a.LogicalType, a.Length, a.Precision, a.Scale) == (field.LogicalType, field.Length, field.Precision, field.Scale))
                    .GroupBy(a => a.SharedDefinitionId ?? a.Id).Take(2).ToList();
                if (matches.Count != 1) continue;
                var source = matches[0].First();
                field.SharedDefinitionId = source.SharedDefinitionId ??= Guid.NewGuid().ToString("N");
                CopyDefinition(source, field);
            }
            else if (field.SharedDefinitionId != null)
                foreach (var peer in available.Where(a => a.SharedDefinitionId == field.SharedDefinitionId))
                    CopyDefinition(field, peer);
        }
        if (uniqueCode)
        {
            var codes = others.SelectMany(e => e.Attributes).Select(a => a.Code)
                .Concat(before.Attributes.Select(a => a.Code)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var field in entity.Attributes.Where(a => a.SharedDefinitionId == null && before.Attributes.All(b => b.Id != a.Id)))
            {
                var code = field.Code;
                for (int n = 2; !codes.Add(field.Code); n++) field.Code = $"{code}_{n}";
            }
        }
        foreach (var owner in others.Append(entity))
            if (owner.Attributes.GroupBy(a => a.Code, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
                throw new InvalidOperationException($"共享属性会导致实体「{owner.DisplayName}」属性代码重复，请修改代码。");
    }

    /// <summary>只同步共享信息，保留本地标识、来源及必填约束。</summary>
    private static void CopyDefinition(LogicalAttribute from, LogicalAttribute to)
    {
        to.DisplayName = from.DisplayName;
        to.Code = from.Code;
        to.LogicalType = from.LogicalType;
        to.RawDataType = from.RawDataType;
        to.Length = from.Length;
        to.Precision = from.Precision;
        to.Scale = from.Scale;
        to.DefaultValue = from.DefaultValue;
        to.Comment = from.Comment;
    }
}
