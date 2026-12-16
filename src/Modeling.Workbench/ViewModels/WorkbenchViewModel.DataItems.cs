using CommunityToolkit.Mvvm.Input;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    /// <summary>概念与逻辑实体共享模型选项，物理表使用数据域。</summary>
    public bool HasDataItemOptions => IsCdmDiagram || IsLdmDiagram;
    /// <summary>允许不同实体主动选择同一个数据项。</summary>
    public bool AllowDataItemReuse => CurrentDocument.AllowDataItemReuse;
    /// <summary>数据项代码唯一时，可通过输入现有名称自动复用。</summary>
    public bool UniqueDataItemCode => CurrentDocument.UniqueDataItemCode;

    /// <summary>切换模型级策略仅影响后续编辑，不重写已有绑定。</summary>
    [RelayCommand]
    private void ToggleDataItemOption(string? option)
    {
        if (!HasDataItemOptions || !TryBeginModelEdit("更改模型选项")) return;
        if (option == "Unique" && !UniqueDataItemCode)
        {
            var codes = IsCdmDiagram ? CurrentDocument.DataItems.Select(i => i.Code)
                : CurrentDocument.LogicalEntities.SelectMany(e => e.Attributes).DistinctBy(a => a.SharedDefinitionId ?? a.Id).Select(a => a.Code);
            var duplicate = codes.GroupBy(c => c, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (duplicate != null)
            {
                StatusMessage = $"代码「{duplicate.Key}」重复，请先消除重复后再启用代码唯一。";
                OnPropertyChanged(nameof(UniqueDataItemCode));
                return;
            }
        }
        _session.ExecuteEdit("更改数据项模型选项", doc =>
        {
            if (option == "Unique") doc.UniqueDataItemCode = !doc.UniqueDataItemCode;
            else doc.AllowDataItemReuse = !doc.AllowDataItemReuse;
        });
        StatusMessage = AllowDataItemReuse && UniqueDataItemCode ? "输入同名同类型的非主键属性将自动复用唯一匹配的数据项。"
            : AllowDataItemReuse ? "可从列表手动复用已有数据项。" : "新属性将使用独立定义。";
    }
}
