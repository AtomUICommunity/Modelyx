using Modeling.Application.Diff;

namespace Modelyx.Mcp.Tools.Results;

/// <summary>一条模型比较结果及属性级差异。</summary>
/// <param name="ChangeKind">新增、修改、删除或待确认。</param>
/// <param name="ObjectKind">应用层用以区分对象类型的标记。</param>
/// <param name="Title">可读的对象标题。</param>
/// <param name="Summary">差异的文本说明。</param>
/// <param name="AmbiguityHint">需要人工匹配时的提示，通常为空。</param>
/// <param name="ExistingObjectId">基线对应对象的稳定 ID，新增对象为空。</param>
/// <param name="PropertyChanges">对象属性的变更明细。</param>
internal sealed record ModelChange(DiffChangeKind ChangeKind, string ObjectKind, string Title, string Summary,
    string? AmbiguityHint, string? ExistingObjectId, IReadOnlyList<DiffPropertyChange> PropertyChanges);
