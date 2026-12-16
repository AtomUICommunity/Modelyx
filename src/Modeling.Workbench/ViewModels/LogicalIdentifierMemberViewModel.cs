namespace Modeling.Workbench.ViewModels;

/// <summary>标识符中的有序属性引用，未能解析的导入引用仍可选中并移除。</summary>
public sealed record LogicalIdentifierMemberViewModel(string Id, LogicalAttributeDraftViewModel? Attribute)
{
    /// <summary>未找到原属性时显示原始标识以便修正。</summary>
    public bool IsMissing => Attribute is null;
}
