using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.Physical;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示表属性“物理选项”页签中单条表级检查约束（CHECK Constraint）的可编辑草稿。
/// </summary>
public sealed partial class TablePropertyCheckViewModel : ObservableObject
{
    private readonly CheckConstraint _original;

    /// <summary>
    /// 基于现有或新建的表级检查约束初始化草稿视图模型。
    /// </summary>
    /// <param name="constraint">表级检查约束领域对象。</param>
    public TablePropertyCheckViewModel(CheckConstraint constraint)
    {
        _original = constraint.Clone();
        Id = constraint.Id;
        _name = constraint.Name;
        _expression = constraint.Expression;
    }

    /// <summary>获取检查约束稳定标识。</summary>
    public string Id { get; }

    /// <summary>获取或设置约束名称（如 <c>CK_Orders_Amount</c>）。</summary>
    [ObservableProperty] private string _name;

    /// <summary>获取或设置 SQL 校验表达式（如 <c>TotalAmount &gt;= 0</c>）。</summary>
    [ObservableProperty] private string _expression;

    /// <summary>指示当前草稿是否存在未保存修改。</summary>
    public bool HasChanges => Name != _original.Name || Expression != _original.Expression;

    /// <summary>
    /// 将当前草稿转换为可提交的领域检查约束对象。
    /// </summary>
    /// <returns>新的 <see cref="CheckConstraint"/> 实例。</returns>
    public CheckConstraint ToCheckConstraint()
    {
        return new CheckConstraint
        {
            Id = Id,
            Name = Name.Trim(),
            Expression = Expression.Trim()
        };
    }
}
