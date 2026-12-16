using Avalonia.Media;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

/// <summary>新建模型对话框中可用的模型类型、工程徽章配色及其第一张图纸。</summary>
/// <param name="Name">在选择列表及默认模型名中显示的名称。</param>
/// <param name="Model">保存到模型文件的主类型。</param>
/// <param name="Diagram">工作台为新模型创建的第一张图纸类型。</param>
/// <param name="DiagramTitle">第一张图纸的名称。</param>
/// <param name="ShortCode">模型类型短编码（如 PDM / CDM / LDM / BPM / OOM）。</param>
/// <param name="Description">面向建模师的一句话能力说明。</param>
/// <param name="AccentHex">类型徽章强调色十六进制值。</param>
public sealed record NewModelType(
    string Name,
    ModelKind Model,
    DiagramKind Diagram,
    string DiagramTitle,
    string ShortCode = "",
    string Description = "",
    string AccentHex = "#254363")
{
    /// <summary>获取短名称（去除括号编码后缀，便于卡片清爽排版）。</summary>
    public string DisplayTitle
    {
        get
        {
            int idx = Name.IndexOf('(');
            return idx > 0 ? Name[..idx].Trim() : Name;
        }
    }

    /// <summary>获取模型类型徽章画刷。</summary>
    public IBrush BadgeBrush => new SolidColorBrush(Color.Parse(string.IsNullOrWhiteSpace(AccentHex) ? "#254363" : AccentHex));
}
