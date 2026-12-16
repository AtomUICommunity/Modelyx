using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>扩展模型对象的声明式字段编辑器和焦点管理。</summary>
public sealed partial class ExtendedObjectPropertiesView : UserControl
{
    /// <summary>把键盘焦点放在首个可见文本字段，支持直接输入新名称。</summary>
    public ExtendedObjectPropertiesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ExtendedObjectPropertiesViewModel vm)
                Dispatcher.UIThread.Post(() =>
                {
                    if (DataContext != vm || !IsEffectivelyVisible) return;
                    if (FieldEditors.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.IsEffectivelyVisible) is { } editor)
                    { editor.Focus(); editor.SelectAll(); }
                    else AcceptButton.Focus();
                }, DispatcherPriority.Loaded);
        };
    }

    /// <summary>防止应用按钮禁用时失去键盘焦点。</summary>
    private void KeepFocusOnApply(object? sender, RoutedEventArgs e) => AcceptButton.Focus();
}
