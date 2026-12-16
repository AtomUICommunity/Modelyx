namespace Modeling.Workbench.ViewModels;

/// <summary>属性选择器显示的人类可读标签和可持久化的对象标识，空标识表示解除关联。</summary>
public sealed record ModelPropertyChoice(string? Id, string Label)
{
    /// <summary>下拉列表显示带模型种类的业务名称。</summary>
    public override string ToString() => Label;
}
