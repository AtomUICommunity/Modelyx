using Modeling.Domain.Logical;

namespace Modeling.Workbench.ViewModels;

/// <summary>表示逻辑实体属性弹窗中可供复用的属性候选，支持同模型共享与跨已打开逻辑模型复用。</summary>
public sealed class LogicalReusableAttributeItem
{
    /// <summary>创建逻辑属性复用候选项。</summary>
    /// <param name="attribute">来源逻辑属性定义。</param>
    /// <param name="isLocal">是否来自当前逻辑模型；跨模型来源将以复用副本方式引入。</param>
    /// <param name="sourceModelName">来源模型显示名称。</param>
    /// <param name="sourceEntityName">来源实体显示名称。</param>
    public LogicalReusableAttributeItem(LogicalAttribute attribute, bool isLocal, string sourceModelName, string sourceEntityName)
    {
        Attribute = attribute ?? throw new ArgumentNullException(nameof(attribute));
        IsLocal = isLocal;
        SourceModelName = sourceModelName;
        SourceEntityName = sourceEntityName;
    }

    /// <summary>来源逻辑属性对象。</summary>
    public LogicalAttribute Attribute { get; }

    /// <summary>是否属于当前逻辑模型。</summary>
    public bool IsLocal { get; }

    /// <summary>来源模型名称。</summary>
    public string SourceModelName { get; }

    /// <summary>来源实体名称。</summary>
    public string SourceEntityName { get; }

    /// <summary>属性业务名称。</summary>
    public string DisplayName => Attribute.DisplayName;

    /// <summary>属性物理代码。</summary>
    public string Code => Attribute.Code;

    /// <summary>来源标签，帮助区分同模型与跨模型属性。</summary>
    public string SourceLabel => IsLocal ? SourceEntityName : $"{SourceModelName} / {SourceEntityName}";

    /// <inheritdoc />
    public override string ToString() => $"{DisplayName} ({Code}) · {SourceLabel}";
}
