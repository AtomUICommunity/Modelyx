using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;

namespace Modeling.Workbench.ViewModels;

public sealed partial class TablePropertiesViewModel
{
    private IReadOnlyList<ModelDocument> _externalModels = [];
    private readonly Dictionary<string, (string? SourceTableId, Column Definition)> _bindings = [];

    /// <summary>来自相同工作区的其他已打开文档，只允许复制类型。</summary>
    internal void SetReuseSources(IEnumerable<ModelDocument> models)
    {
        _externalModels = models.ToList();
        RefreshCandidates();
    }

    /// <summary>无输入时优先同名候选，输入关键词后跨当前工作区检索名称或代码。</summary>
    [ObservableProperty] private string _definitionSearch = "";
    partial void OnDefinitionSearchChanged(string value) => RefreshCandidates();

    /// <summary>候选仅按业务名称或代码筛选，不自动合并。</summary>
    [ObservableProperty] private IReadOnlyList<ColumnReuseCandidate> _reuseCandidates = [];
    /// <summary>当前候选，明确操作后才会写入表草稿。</summary>
    [ObservableProperty] private ColumnReuseCandidate? _reuseCandidate;
    /// <summary>当前同名字段选择器或已选定义的可见性。</summary>
    [ObservableProperty] private bool _showReuse;
    /// <summary>明确标识共享定义与导入副本的区别。</summary>
    [ObservableProperty] private string _reuseNotice = "";

    partial void OnSelectedColumnChanged(TablePropertyColumnViewModel? value) => RefreshCandidates();

    /// <summary>切换行或编辑名称与代码时重新匹配，限定同一站点与团队。</summary>
    private void RefreshCandidates()
    {
        var results = new List<ColumnReuseCandidate>();
        if (SelectedColumn is { } row)
        {
            foreach (var model in _externalModels.Prepend(_session.Document))
            {
                bool local = model == _session.Document;
                foreach (var table in model.Tables.Where(t => !local || t.Id != _source.Id))
                foreach (var col in table.Columns)
                {
                    string query = DefinitionSearch.Trim();
                    if (query.Length == 0 ? !Matches(row.Code, col.Code) && !Matches(row.Name, col.DisplayName)
                        : !col.Code.Contains(query, StringComparison.OrdinalIgnoreCase) && !col.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                    var def = col.Clone();
                    if (model.TargetDialect != _session.Document.TargetDialect) def.DialectTypeOverride = null;
                    var domain = model.Domains.FirstOrDefault(d => d.Id == col.DomainId);
                    if (domain != null)
                    {
                        def.LogicalType = domain.LogicalType;
                        def.Length = domain.Length;
                        def.Precision = domain.Precision;
                        def.Scale = domain.Scale;
                        def.DialectTypeOverride = domain.RawTypeDialect == _session.Document.TargetDialect ? domain.RawDataType : null;
                    }
                    string type = def.DialectTypeOverride ?? def.LogicalType + (def.Length != null ? $"({def.Length})" :
                        def.Precision != null ? $"({def.Precision},{def.Scale ?? 0})" : "");
                    string action = local ? "共用域" : "复制为本地域";
                    results.Add(new($"{action} · {model.DisplayName} / {table.Schema}.{table.Code}.{col.Code} · {col.DisplayName} · {type}", local ? table.Id : null, def));
                }
            }
        }
        ReuseCandidates = results;
        ReuseCandidate = results.FirstOrDefault();
        bool bound = SelectedColumn != null && _bindings.ContainsKey(SelectedColumn.Id);
        ShowReuse = SelectedColumn != null;
        ReuseNotice = bound ? "已选定义，应用后生效" : results.Count == 0 ? "无匹配列" : DefinitionSearch.Trim().Length == 0 ? "发现同名列" : $"匹配 {results.Count} 列";
        static bool Matches(string? input, string name) => !string.IsNullOrWhiteSpace(input) &&
            string.Equals(input.Trim(), name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>暂存绑定，不覆盖目标列的标识、必填、主键、默认值和业务注释。</summary>
    [RelayCommand]
    private void ReuseDefinition()
    {
        if (SelectedColumn is not { } row || ReuseCandidate is not { } selected) return;
        _bindings[row.Id] = (selected.SourceTableId, selected.Definition);
        ReuseNotice = $"已选 {selected.Definition.Code}，应用后生效";
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>检查物理表代码是否与其他已打开物理模型中的表代码冲突。</summary>
    /// <param name="code">待校验的物理表代码。</param>
    /// <returns>冲突来源模型名；无冲突时返回空。</returns>
    private string? FindExternalTableCodeConflict(string code)
    {
        foreach (var model in _externalModels)
        {
            if (model.Tables.Any(t => string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase)))
                return model.DisplayName;
        }
        return null;
    }

    /// <summary>检查新增或改名列代码是否与本模型其他表或其他已打开物理模型的列代码冲突。</summary>
    /// <param name="code">待校验的列代码。</param>
    /// <returns>冲突来源位置描述；无冲突时返回空。</returns>
    private string? FindReusableColumnCodeConflict(string code)
    {
        foreach (var table in _session.Document.Tables.Where(t => t.Id != _source.Id))
        {
            if (table.Columns.Any(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase)))
                return $"当前模型 / {table.DisplayName} ({table.Code})";
        }
        foreach (var model in _externalModels)
        {
            foreach (var table in model.Tables)
            {
                if (table.Columns.Any(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase)))
                    return $"{model.DisplayName} / {table.DisplayName} ({table.Code})";
            }
        }
        return null;
    }

    /// <summary>放弃本次定义选择，保留独立草稿。</summary>
    [RelayCommand]
    private void KeepIndependent()
    {
        if (SelectedColumn != null) _bindings.Remove(SelectedColumn.Id);
        ShowReuse = false;
        ApplyCommand.NotifyCanExecuteChanged();
    }
}
