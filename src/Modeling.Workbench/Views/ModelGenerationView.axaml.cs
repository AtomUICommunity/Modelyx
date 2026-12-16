using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>
/// 跨模型生成向导与对象重命名（<c>F2</c>）组合模态视图，负责弹出时自动聚焦输入框。
/// </summary>
public sealed partial class ModelGenerationView : UserControl
{
    /// <summary>初始化跨模型生成与重命名弹窗视图。</summary>
    public ModelGenerationView() => InitializeComponent();

    /// <summary>浮层可见状态变化时自动聚焦对应名称输入框并全选文本。</summary>
    /// <param name="change">依赖属性变更参数。</param>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (!IsEffectivelyVisible || DataContext is not WorkbenchViewModel vm) return;
                if (vm.IsRenameDialogOpen)
                {
                    RenameInputBox.Focus();
                    RenameInputBox.SelectAll();
                }
                else if (vm.IsModelGenerationOpen && vm.GenerateAsNewModelDocument)
                {
                    GenerationModelNameBox.Focus();
                    GenerationModelNameBox.SelectAll();
                }
            }, DispatcherPriority.Input);
        }
    }
}
