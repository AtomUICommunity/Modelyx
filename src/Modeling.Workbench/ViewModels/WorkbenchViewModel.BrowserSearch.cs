using CommunityToolkit.Mvvm.ComponentModel;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    private CancellationTokenSource? _browserSearch;

    /// <summary>非空搜索词使用虚拟列表，原树保持展开和滚动状态。</summary>
    [ObservableProperty] private bool _isBrowserSearchActive;

    /// <summary>仅在当前搜索已结束时提示没有结果。</summary>
    [ObservableProperty] private bool _hasNoBrowserMatches;

    /// <summary>仅为命中节点及其路径创建结果行，由界面一次替换。</summary>
    [ObservableProperty] private IReadOnlyList<BrowserSearchResult> _browserSearchResults = [];

    /// <summary>选中搜索行时沿用对象树的定位与属性命令。</summary>
    [ObservableProperty] private BrowserSearchResult? _selectedBrowserSearchResult;

    partial void OnSelectedBrowserSearchResultChanged(BrowserSearchResult? value)
    {
        if (value != null) SelectedBrowserTreeNode = value.Node;
    }

    /// <summary>切换模型、清空关键词或替换树时，释放旧结果对模型会话的引用。</summary>
    internal void CancelBrowserSearch()
    {
        _browserSearch?.Cancel();
        _browserSearch = null;
        HasNoBrowserMatches = false;
        SelectedBrowserSearchResult = null;
        BrowserSearchResults = [];
    }

    /// <summary>合并连续输入。清空搜索框时直接显示原树，无须重新生成或展开节点。</summary>
    internal void ScheduleBrowserSearch()
    {
        CancelBrowserSearch();
        string keyword = SearchText?.Trim() ?? "";
        IsBrowserSearchActive = keyword.Length > 0;
        if (!IsBrowserSearchActive || WorkspaceExplorerRoots.FirstOrDefault() is not { } root) return;
        _browserSearch = new CancellationTokenSource();
        _ = SearchBrowserAsync(root, keyword, _browserSearch);
    }

    /// <summary>后台只读取已发布的节点文本与固定子树。新树整体替换，过期结果不得回写。</summary>
    private async Task SearchBrowserAsync(BrowserTreeNodeViewModel root, string keyword, CancellationTokenSource request)
    {
        try
        {
            await Task.Delay(140, request.Token);
            var rows = await Task.Run(() => FilterBrowser(root, keyword, request.Token), request.Token);
            if (_browserSearch == request && !request.IsCancellationRequested)
            {
                BrowserSearchResults = rows;
                HasNoBrowserMatches = rows.Count == 0;
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally
        {
            if (_browserSearch == request) _browserSearch = null;
            request.Dispose();
        }
    }

    /// <summary>按原树顺序保留匹配路径。表或实体命中时一并显示其成员，不展开无关模型。</summary>
    private static List<BrowserSearchResult> FilterBrowser(BrowserTreeNodeViewModel root, string keyword, CancellationToken token)
    {
        List<BrowserSearchResult> rows = [];
        Visit(root, 0, false);
        return rows;

        bool Matches(string? text) => text?.Contains(keyword, StringComparison.OrdinalIgnoreCase) == true;

        void Visit(BrowserTreeNodeViewModel node, int depth, bool include)
        {
            token.ThrowIfCancellationRequested();
            bool match = include || Matches(node.Title) || Matches(node.Subtitle) || Matches(node.SearchAlias) || Matches(node.ProjectLocation);
            if (!match && node.Children.Count == 0) return;
            int start = rows.Count;
            rows.Add(new(node, depth));
            bool includeMembers = include || match && node.Category is "Table" or "CdmEntity" or "LogicalEntity" or "OomClassifier" or "PhysicalPackage";
            foreach (var child in node.Children) Visit(child, depth + 1, includeMembers);
            if (!match && rows.Count == start + 1) rows.RemoveAt(start);
        }
    }
}
