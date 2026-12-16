namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示新建模型向导中的预置模板或扩展定义（<c>.xem</c>）可选项。
/// </summary>
/// <param name="Key">模板稳定键名（如 <c>Blank</c>、<c>EnterpriseAudit</c>、<c>GovernanceXem</c>）。</param>
/// <param name="DisplayName">显示在新建向导下拉列表中的中文标题。</param>
/// <param name="Description">模板功能与预加载扩展说明。</param>
public sealed record NewModelTemplateOption(string Key, string DisplayName, string Description);
