using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Modeling.Domain.Conceptual;
using Modeling.ModelXml.Parsing;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>在工作台内显示选择器，桌面及浏览器共用。</summary>
public sealed class StandardTypeButton : Button
{
    protected override Type StyleKeyOverride => typeof(Button);

    public StandardTypeButton()
    {
        Content = "…";
        Width = 36;
        MinHeight = 32;
        Padding = new Thickness(0);
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
        VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center;
        Background = Avalonia.Media.Brushes.Transparent;
        Cursor = new Cursor(StandardCursorType.Hand);
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        ToolTip.SetTip(this, "选择标准数据类型");
        Avalonia.Automation.AutomationProperties.SetName(this, "选择标准数据类型");
    }

    protected override void OnClick()
    {
        base.OnClick();
        if (this.FindAncestorOfType<WorkbenchView>() is not { Content: Grid host, DataContext: WorkbenchViewModel vm }) return;
        var source = DataContext switch
        {
            AuditFieldViewModel audit => audit.Editor,
            ConceptualAttributeDraftViewModel row => row,
            TablePropertyColumnViewModel column => column.CreateEditor(),
            _ => null
        };
        if (source == null || host.Children.OfType<StandardTypePicker>().Any()) return;
        new StandardTypePicker().Open(host, this, source, vm);
    }
}

public sealed partial class StandardTypePicker : UserControl
{
    private Action<bool>? _finish;

    public StandardTypePicker()
    {
        InitializeComponent();
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            _finish?.Invoke(false);
        };
    }

    internal void Open(Grid host, StandardTypeButton button, ConceptualAttributeDraftViewModel source, WorkbenchViewModel vm)
    {
        var draft = new ConceptualAttributeDraftViewModel(new(), new DataItem { DisplayName = "字段", Code = "字段" });
        Copy(source, draft);
        DataContext = draft;
        PanelBody.Background = vm.SelectedTheme.PanelBgBrush;
        // 未调整参数时保留原生 PDM 的方言覆写和数据域绑定。
        var initial = (draft.SelectedType, draft.Length, draft.Precision, draft.Scale, draft.CustomType);
        var group = Guid.NewGuid().ToString();
        RadioButton? current = null;
        foreach (var type in ConceptualDataType.Choices.OrderBy(t => t.Code is "IVL" or "GUID" or "JSON"))
        {
            var panel = type.Code switch
            {
                "I" or "SI" or "LI" or "BT" or "N" or "DC" or "F" or "SF" or "LF" or "MN" or "NO" or "BL" => Numbers,
                "A" or "VA" or "LA" or "LVA" or "TXT" or "MBT" or "VMBT" or "D" or "T" or "DT" or "TS" => Strings,
                _ => Others
            };
            string? title = type.Code switch
            {
                "I" => "数值与布尔", "A" => "字符与文本", "D" => "日期与时间",
                "BIN" => "二进制与图像", "OTHER" => "其他", "IVL" => "扩展", _ => null
            };
            if (title != null) panel.Children.Add(new TextBlock { Text = title, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0,6,0,4) });
            var radio = new RadioButton { Content = type.Label, GroupName = group, MinHeight = 28, FontSize = 13 };
            radio.IsCheckedChanged += (_, _) => { if (radio.IsChecked == true) { draft.SelectedType = type; Message.Text = ""; } };
            panel.Children.Add(radio);
            if (type == draft.SelectedType) current = radio;
        }
        _finish = ok =>
        {
            if (ok)
            {
                if (draft.Validate() is { } error) { Message.Text = error; return; }
                if (button.DataContext is TablePropertyColumnViewModel column)
                {
                    if (initial != (draft.SelectedType, draft.Length, draft.Precision, draft.Scale, draft.CustomType))
                        column.SelectType(draft.ToDataItem());
                }
                else Copy(draft, source);
                if (button.DataContext is AuditFieldViewModel audit && draft.SelectedType.Code == "NO") audit.IsRequired = true;
            }
            host.Children.Remove(this);
            button.Focus();
        };
        ZIndex = 10000;
        host.Children.Add(this);
        if (current != null) { current.IsChecked = true; current.Focus(); }
    }

    private static void Copy(ConceptualAttributeDraftViewModel source, ConceptualAttributeDraftViewModel destination)
    {
        destination.SelectedType = source.SelectedType;
        destination.Length = source.Length;
        destination.Precision = source.Precision;
        destination.Scale = source.Scale;
        destination.CustomType = source.CustomType;
    }

    private void Cancel(object? sender, RoutedEventArgs e) => _finish?.Invoke(false);
    private void Accept(object? sender, RoutedEventArgs e) => _finish?.Invoke(true);
}
