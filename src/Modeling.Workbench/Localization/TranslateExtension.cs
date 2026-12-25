using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Localization;

/// <summary>同时观察原始绑定和界面语言，仅用于应用提供的显示文字。</summary>
public sealed class TranslateExtension(BindingBase value) : MarkupExtension, IMultiValueConverter
{
    /// <summary>可选的单参数格式资源键。</summary>
    public string? Format { get; set; }

    /// <inheritdoc/>
    public override object ProvideValue(IServiceProvider serviceProvider) => new MultiBinding
    {
        Bindings = { value, CompiledBinding.Create<UiText, string>(x => x.Language, UiText.Current) },
        Converter = this
    };

    /// <inheritdoc/>
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values[0] is null || values[0] == global::Avalonia.AvaloniaProperty.UnsetValue) return string.Empty;
        if (values[0] is BrowserTreeNodeViewModel node)
            return Format == "Subtitle" ? NodeSubtitle(node) : NodeTitle(node);
        if (values[0] is DiagramTabViewModel tab)
            return $"{tab.Name} ({CountLabel(tab.SymbolCountText)})";
        if (values[0] is ValueTuple<int, int, int> counts)
            return string.Format(culture, UiText.Get("DiagnosticCounts"), counts.Item1, counts.Item2, counts.Item3);
        var text = values[0] is string label ? UiText.Translate(label) : values[0];
        return Format is null ? text : string.Format(culture, UiText.Get(Format), text);
    }

    // 限定为内置分组。项目目录、模型、图纸、表和字段即使与菜单同名也不翻译。
    private static string NodeTitle(BrowserTreeNodeViewModel node)
    {
        if (node.Category == "WorkspaceRoot") return UiText.Get("TreeRoot");
        if (node.Category != "Folder") return node.DisplayTitle;
        int split = node.Title.LastIndexOf(" (", StringComparison.Ordinal);
        return split < 0 ? UiText.Translate(node.Title) : UiText.Translate(node.Title[..split]) + node.Title[split..];
    }

    private static string NodeSubtitle(BrowserTreeNodeViewModel node) => node.Category switch
    {
        "WorkspaceRoot" or "WorkspaceFolder" or "Diagram" or "Table" or "CdmEntity" or "LogicalEntity" => CountLabel(node.Subtitle),
        "ModelRelation" when node.BadgeText == "REL" => UiText.Translate(node.Subtitle),
        _ => node.Subtitle
    };

    private static string CountLabel(string text)
    {
        int index = text.IndexOf(' ');
        if (index < 1 || !int.TryParse(text.AsSpan(0, index), out int count)) return text;
        string? key = text[(index + 1)..] switch
        {
            "图元" => "ObjectCount", "列" => "ColumnCount", "属性" => "AttributeCount", "模型" => "ModelCount", _ => null
        };
        return key is null ? text : string.Format(UiText.Get(key), count);
    }
}
