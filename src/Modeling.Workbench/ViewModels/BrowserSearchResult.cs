using Avalonia;

namespace Modeling.Workbench.ViewModels;

/// <summary>搜索行复用对象树节点及其所属会话，缩进反映对象的原始层级。</summary>
public sealed record BrowserSearchResult(BrowserTreeNodeViewModel Node, int Depth)
{
    /// <summary>搜索结果不需要展开按钮，使用较窄的分级缩进。</summary>
    public Thickness Indent => new(Depth * 12, 0, 0, 0);
}
