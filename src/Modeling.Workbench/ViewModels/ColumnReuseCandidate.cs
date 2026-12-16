using Modeling.Domain.Physical;

namespace Modeling.Workbench.ViewModels;

/// <summary>同名列的来源及类型快照。跨文件不能把另一个文件的对象标识当成本地引用。</summary>
public sealed record ColumnReuseCandidate(string Label, string? SourceTableId, Column Definition)
{
    /// <summary>在候选列表中明确区分引用与复制。</summary>
    public override string ToString() => Label;
}
