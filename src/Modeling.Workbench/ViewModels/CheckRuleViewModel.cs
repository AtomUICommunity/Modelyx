using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Application.Diagnostics;
using Modeling.Application.Validation;

namespace Modeling.Workbench.ViewModels;

/// <summary>表示检查模型参数中的一条规则。级别为默认时沿用校验器对该问题的判定。</summary>
public sealed partial class CheckRuleViewModel(string code, string description, DiagnosticSeverity defaultSeverity = DiagnosticSeverity.Error) : ObservableObject
{
    /// <summary>获取校验器提供的稳定规则标识，供跨次检查匹配参数。</summary>
    public string Code { get; } = code;

    /// <summary>获取对象种类及规则的中文名称。</summary>
    public string Description { get; } = description;

    /// <summary>表示未进行覆盖时该内置规则的报告级别。</summary>
    public DiagnosticSeverity DefaultSeverity { get; } = defaultSeverity;

    /// <summary>获取校验器是否对该规则提供自动更正。</summary>
    public bool SupportsAutoCorrection => ModelCheckCorrection.Supports(Code);

    /// <summary>获取或设置检查时是否自动更正命中的对象。默认保留问题供手动确认。</summary>
    [ObservableProperty] private bool _autoCorrect;

    /// <summary>获取或设置本次是否报告违反该规则的对象。</summary>
    [ObservableProperty] private bool _isEnabled = true;

    /// <summary>获取或设置本次规则的级别。0 沿用默认，1 为错误，2 为警告。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SeverityLabel))] private int _severityIndex;

    /// <summary>显示本次检查沿用默认级别，或使用手工设置的严重级别。</summary>
    public string SeverityLabel => SeverityIndex switch
    {
        1 => "错误", 2 => "警告",
        _ => DefaultSeverity switch { DiagnosticSeverity.Error => "错误", DiagnosticSeverity.Warning => "警告", _ => "提示" }
    };

    /// <summary>创建参数窗口使用的草稿。取消窗口不会改动已确认的选项。</summary>
    public CheckRuleViewModel Copy() => new(Code, Description, DefaultSeverity) { IsEnabled = IsEnabled, SeverityIndex = SeverityIndex, AutoCorrect = AutoCorrect };
}
