using AtomUI;
using AtomUI.Localization;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Modeling.Workbench.Localization;

/// <summary>桌面和浏览器共用的界面语言，不修改线程区域设置或模型内容。</summary>
public sealed class UiText : ObservableObject
{
    private static readonly string[] Codes = ["zh-CN", "en-US", "ja-JP"];
    private readonly Dictionary<string, string[]> _strings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _sourceKeys = new(StringComparer.Ordinal);
    private ResourceDictionary? _resources;
    private int _index;

    /// <summary>当前应用内所有工作台视图共用一个语言选择。</summary>
    public static UiText Current { get; } = new();

    /// <summary>语言名称始终使用对应语言书写。</summary>
    public static IReadOnlyList<string> Names { get; } = Array.AsReadOnly(["简体中文", "English", "日本語"]);

    /// <summary>存储稳定的语言代码，不依赖列表顺序。</summary>
    public string Language => Codes[_index];

    /// <summary>设置面板中选中的语言。</summary>
    public int Index => _index;

    private UiText()
    {
        using var stream = typeof(UiText).Assembly.GetManifestResourceStream("Modelyx.Strings.tsv")
            ?? throw new InvalidOperationException("Missing Modelyx.Strings.tsv");
        using var reader = new StreamReader(stream);
        if (reader.ReadLine() != "Key\t" + string.Join('\t', Codes))
            throw new InvalidDataException("Invalid language columns");
        while (reader.ReadLine() is { } line)
        {
            var cells = line.Split('\t');
            if (cells.Length != Codes.Length + 1 || cells.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException($"Invalid translation row: {cells[0]}");
            _strings.Add(cells[0], cells[1..]);
            _sourceKeys.TryAdd(cells[1], cells[0]);
        }
    }

    /// <summary>按资源键读取界面文案。</summary>
    public static string Get(string key) => Current._strings[key][Current._index];

    /// <summary>只格式化界面模板，参数中的用户内容保持原文。</summary>
    public static string Format(string key, params object?[] args) => string.Format(Get(key), args);

    /// <summary>只查找完整的内置标签，未收录的文字保留原样。</summary>
    internal static string Translate(string label) =>
        Current._sourceKeys.TryGetValue(label, out var key) ? Get(key) : label;

    /// <summary>恢复旧设置时，缺失或未知的语言回退到简体中文。</summary>
    public static int IndexOf(string? code) => Math.Max(0, Array.IndexOf(Codes, code));

    /// <summary>一次性替换整份资源，避免逐项刷新整棵视图树。</summary>
    internal void Select(int index)
    {
        if ((uint)index >= Codes.Length) return;
        var app = global::Avalonia.Application.Current;
        if (_index == index && (app is null || (_resources is not null && app.Resources.MergedDictionaries.Contains(_resources)))) return;
        _index = index;
        if (app is not null)
        {
            var resources = new ResourceDictionary();
            foreach (var (key, translations) in _strings)
                resources.Add("Ui." + key, translations[index]);
            var dictionaries = app.Resources.MergedDictionaries;
            int position = _resources is null ? -1 : dictionaries.IndexOf(_resources);
            if (position < 0) dictionaries.Add(resources);
            else dictionaries[position] = resources;
            _resources = resources;
            // AtomUI 缺少完整的 ja-JP 控件翻译（ATOMUIREG014），日语界面中的内置控件沿用英文。
            app.GetLanguageManager()?.ChangeLanguage(Language == "zh-CN" ? LanguageTags.ZhCN : LanguageTags.EnUS);
        }
        OnPropertyChanged(nameof(Language));
        OnPropertyChanged(nameof(Index));
    }
}
