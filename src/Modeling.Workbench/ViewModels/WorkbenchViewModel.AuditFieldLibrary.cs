using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    /// <summary>打开维护窗口时读取的版本，保存时据此识别其他窗口已提交的更新。</summary>
    private string? _auditDraftRevision;

    /// <summary>当前模型生成向导显示的字段；选择状态属于源文档会话。</summary>
    public ObservableCollection<AuditFieldViewModel> GenerationAuditFields { get; } = [];

    /// <summary>向导仅依赖可选行，不要求先打开字段库编辑窗口。</summary>
    public bool CanSelectAuditFields => !AuditLibraryBusy && GenerationAuditFields.Count > 0;

    private bool _selectingAuditFields;
    public bool? AllAuditFieldsSelected
    {
        get
        {
            int count = GenerationAuditFields.Count(f => f.IsSelected);
            return count == 0 ? false : count == GenerationAuditFields.Count ? true : null;
        }
        set
        {
            if (!value.HasValue) return;
            _selectingAuditFields = true;
            try { foreach (var row in GenerationAuditFields) row.IsSelected = value.Value; }
            finally { _selectingAuditFields = false; }
            OnPropertyChanged();
        }
    }

    /// <summary>部分选中时补齐选择，只有全选状态才清空。</summary>
    [RelayCommand]
    private void ToggleAllAuditFields()
    {
        if (CanSelectAuditFields) AllAuditFieldsSelected = AllAuditFieldsSelected != true;
    }

    private void AuditSelectionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!_selectingAuditFields && e.PropertyName == nameof(AuditFieldViewModel.IsSelected))
            OnPropertyChanged(nameof(AllAuditFieldsSelected));
    }

    /// <summary>维护窗口的草稿；取消时清空，对其他模型不可见。</summary>
    public ObservableCollection<AuditFieldViewModel> AuditFieldDrafts { get; } = [];

    /// <summary>管理窗口可以由工具菜单独立打开，也可以嵌套在生成向导内。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsModelGenerationOrRenameOpen))]
    private bool _isAuditFieldLibraryOpen;

    /// <summary>正在读写本机或浏览器的字段库时暂停提交，避免重复保存。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEditAuditFieldLibrary), nameof(CanSelectAuditFields))]
    private bool _auditLibraryBusy;

    /// <summary>读取成功后才允许修改或确认，防止读取失败被当成一个可覆盖的空库。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEditAuditFieldLibrary))] private bool _auditLibraryLoaded;

    /// <summary>维护窗口可编辑、可保存的实际状态。</summary>
    public bool CanEditAuditFieldLibrary => AuditLibraryLoaded && !AuditLibraryBusy;

    /// <summary>字段定义校验或存储错误，用于维护窗口中原地更正。</summary>
    [ObservableProperty] private string _auditLibraryError = "";

    /// <summary>打开生成向导时从存储刷新所有字段，在同一源文档中保留仍存在的勾选。</summary>
    private async Task LoadGenerationAuditFieldsAsync()
    {
        AuditLibraryBusy = true;
        try
        {
            await Workspace.AuditFieldLibrary.LoadAsync();
            RefreshGenerationAuditFields();
        }
        catch (Exception ex)
        {
            GenerationAuditFields.Clear();
            OnPropertyChanged(nameof(AllAuditFieldsSelected));
            ModelGenerationError = $"无法读取审计字段库：{ex.Message}";
        }
        finally { AuditLibraryBusy = false; }
    }

    /// <summary>按稳定字段标识恢复勾选，改显示名、类型或代码后仍选择同一项。</summary>
    private void RefreshGenerationAuditFields()
    {
        var selected = GenerationAuditFields.Where(row => row.IsSelected).Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        GenerationAuditFields.Clear();
        foreach (var field in Workspace.AuditFieldLibrary.Fields)
        {
            var row = AuditFieldViewModel.FromDefinition(field);
            row.IsSelected = selected.Contains(row.Id);
            row.PropertyChanged += AuditSelectionChanged;
            GenerationAuditFields.Add(row);
        }
        OnPropertyChanged(nameof(AllAuditFieldsSelected));
        OnPropertyChanged(nameof(CanSelectAuditFields));
    }

    /// <summary>从存储读取新版本并创建编辑副本，已经打开的窗口保留当前未提交输入。</summary>
    [RelayCommand]
    private async Task OpenAuditFieldLibraryAsync()
    {
        if (IsAuditFieldLibraryOpen || AuditLibraryBusy) return;
        IsAuditFieldLibraryOpen = true;
        AuditLibraryBusy = true;
        AuditLibraryLoaded = false;
        AuditLibraryError = "";
        _auditDraftRevision = null;
        AuditFieldDrafts.Clear();
        try
        {
            await Workspace.AuditFieldLibrary.LoadAsync();
            _auditDraftRevision = Workspace.AuditFieldLibrary.Revision;
            foreach (var field in Workspace.AuditFieldLibrary.Fields)
                AuditFieldDrafts.Add(AuditFieldViewModel.FromDefinition(field));
            AuditLibraryLoaded = true;
        }
        catch (Exception ex) { AuditLibraryError = $"无法读取审计字段库：{ex.Message}"; }
        finally { AuditLibraryBusy = false; }
    }

    /// <summary>追加空白定义，由用户填写字段名称、代码与类型。</summary>
    [RelayCommand]
    private void AddAuditFieldDraft()
    {
        if (CanEditAuditFieldLibrary) AuditFieldDrafts.Add(new AuditFieldViewModel());
    }

    /// <summary>只从草稿移除选中的字段，按保存才更新共享库。</summary>
    [RelayCommand]
    private void RemoveAuditFieldDraft(AuditFieldViewModel? row)
    {
        if (CanEditAuditFieldLibrary && row != null) AuditFieldDrafts.Remove(row);
    }

    /// <summary>一次性保存本次全部变更；失败时保留草稿，并展示具体原因。</summary>
    [RelayCommand]
    private async Task SaveAuditFieldLibraryAsync()
    {
        if (!CanEditAuditFieldLibrary || !IsAuditFieldLibraryOpen) return;
        AuditLibraryBusy = true;
        AuditLibraryError = "";
        try
        {
            var fields = AuditFieldDrafts.Select(row => row.ToDefinition()).ToArray();
            await Workspace.AuditFieldLibrary.SaveAsync(fields, _auditDraftRevision);
            RefreshGenerationAuditFields();
            if (IsModelGenerationOpen) ModelGenerationError = "";
            StatusMessage = $"已保存审计字段库，共 {fields.Length} 项。";
            IsAuditFieldLibraryOpen = false;
            AuditFieldDrafts.Clear();
        }
        catch (Exception ex) { AuditLibraryError = ex.Message; }
        finally { AuditLibraryBusy = false; }
    }

    /// <summary>退出维护窗口并放弃未保存输入；从向导打开时返回原向导。</summary>
    [RelayCommand]
    private void CancelAuditFieldLibrary()
    {
        if (AuditLibraryBusy) return;
        AuditFieldDrafts.Clear();
        AuditLibraryError = "";
        IsAuditFieldLibraryOpen = false;
    }
}
