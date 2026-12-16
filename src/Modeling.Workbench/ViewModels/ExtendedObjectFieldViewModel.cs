using CommunityToolkit.Mvvm.ComponentModel;

namespace Modeling.Workbench.ViewModels;

/// <summary>扩展模型属性表的一个字段，文本或对象选择都转换为可验证的草稿值。</summary>
public sealed partial class ExtendedObjectFieldViewModel : ObservableObject
{
    private readonly string _original;
    /// <summary>从真实模型字段初始化，不在用户输入过程中写入会话。</summary>
    public ExtendedObjectFieldViewModel(string key, string label, string? value, bool multiline = false,
        IEnumerable<ModelPropertyChoice>? choices = null)
    {
        Key = key;
        Label = label;
        _original = _value = value ?? "";
        IsMultiline = multiline;
        if (choices != null)
        {
            var list = choices.ToList();
            if (list.All(c => (c.Id ?? "") != _original)) list.Add(new(_original, _original));
            Choices = list;
            _selectedChoice = list.First(c => (c.Id ?? "") == _original);
        }
    }
    /// <summary>对应模型属性的稳定字段标识。</summary>
    public string Key { get; }
    /// <summary>向用户显示的说明。</summary>
    public string Label { get; }
    /// <summary>长文本支持换行。</summary>
    public bool IsMultiline { get; }
    /// <summary>单行文本字段。</summary>
    public bool IsText => !IsChoice && !IsMultiline;
    /// <summary>是否使用枚举或模型对象选择器。</summary>
    public bool IsChoice => Choices != null;
    /// <summary>枚举或稳定标识与显示名映射。</summary>
    public IReadOnlyList<ModelPropertyChoice>? Choices { get; }
    /// <summary>当前草稿值。</summary>
    [ObservableProperty] private string _value;
    /// <summary>选择器关联到当前草稿值。</summary>
    [ObservableProperty] private ModelPropertyChoice? _selectedChoice;
    /// <summary>是否存在尚未应用的修改。</summary>
    public bool IsChanged => Value != _original;
    partial void OnValueChanged(string value)
    {
        if (Choices != null) SelectedChoice = Choices.FirstOrDefault(c => (c.Id ?? "") == value);
    }
    partial void OnSelectedChoiceChanged(ModelPropertyChoice? value)
    {
        if (value != null) Value = value.Id ?? "";
    }
}
