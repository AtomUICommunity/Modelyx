namespace Modeling.Workbench.ViewModels;

/// <summary>下拉列表中的生成目标。已关闭的目标只在用户确认后加载并核对身份。</summary>
public sealed record PdmGenerationTarget(string Label, WorkbenchViewModel? Editor, string? Path, string? DocumentId, bool Native = false)
{
    /// <summary>显示可区分的目标名称，完整路径在下拉框下方单独列出。</summary>
    public override string ToString() => Label;
}
