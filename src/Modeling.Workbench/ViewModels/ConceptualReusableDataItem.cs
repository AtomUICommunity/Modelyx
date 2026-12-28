using Modeling.Domain.Conceptual;
using Modeling.ModelXml.Parsing;

namespace Modeling.Workbench.ViewModels;

/// <summary>表示概念实体属性弹窗中可供复用的一条共享数据项候选，支持本模型共享与跨已打开模型引入。</summary>
public sealed class ConceptualReusableDataItem
{
    /// <summary>创建可复用数据项候选项，并生成展示用的类型规格摘要。</summary>
    /// <param name="dataItem">原始数据项定义。</param>
    /// <param name="isLocal">是否来自当前正在编辑的概念模型；为 <c>true</c> 时共享同一数据项标识，否则按复用复制到本模型。</param>
    /// <param name="sourceModelName">来源模型显示名称，跨模型复用时用于提示来源。</param>
    /// <param name="ownerSummary">引用该数据项的实体概要，用于快速辨别业务上下文。</param>
    public ConceptualReusableDataItem(DataItem dataItem, bool isLocal, string sourceModelName, string ownerSummary = "")
    {
        DataItem = dataItem ?? throw new ArgumentNullException(nameof(dataItem));
        IsLocal = isLocal;
        SourceModelName = sourceModelName;
        OwnerSummary = ownerSummary;
        TypeSummary = FormatTypeSummary(dataItem);
    }

    /// <summary>候选项对应的数据项实体。</summary>
    public DataItem DataItem { get; }

    /// <summary>是否属于当前文档内的数据项。</summary>
    public bool IsLocal { get; }

    /// <summary>数据项所属的模型名称。</summary>
    public string SourceModelName { get; }

    /// <summary>当前引用此数据项的实体摘要，可能为空。</summary>
    public string OwnerSummary { get; }

    /// <summary>数据项业务名称。</summary>
    public string DisplayName => DataItem.DisplayName;

    /// <summary>数据项物理代码。</summary>
    public string Code => DataItem.Code;

    /// <summary>紧凑的数据类型与长度/精度摘要，例如 <c>VA(64)</c> 或 <c>N(18,2)</c>。</summary>
    public string TypeSummary { get; }

    /// <summary>来源徽标文本，区分本模型与跨模型复用来源。</summary>
    public string SourceBadge => IsLocal ? "本模型" : $"跨模型 · {SourceModelName}";

    /// <summary>组合下拉或列表辅助搜索的完整描述。</summary>
    public string SearchDescription => string.IsNullOrWhiteSpace(OwnerSummary)
        ? $"{SourceBadge} · {TypeSummary}"
        : $"{SourceBadge} · {OwnerSummary}";

    /// <summary>格式化数据项的逻辑类型和长度/精度摘要。</summary>
    /// <param name="item">待格式化的数据项。</param>
    /// <returns>适合在界面徽标中展示的紧凑类型文本。</returns>
    public static string FormatTypeSummary(DataItem item)
    {
        var type = ConceptualDataType.Resolve(item.LogicalType, item.RawDataType);
        if (type.IsCustom && !string.IsNullOrWhiteSpace(item.RawDataType))
            return item.RawDataType!;
        if (type.HasLength)
        {
            if (ConceptualDataType.IsMax(item.RawDataType)) return $"{type.Code}(MAX)";
            if (item.Length is { } len) return $"{type.Code}({len})";
        }
        else if (type.HasPrecision && item.Precision is { } precision)
        {
            return item.Scale is { } scale ? $"{type.Code}({precision},{scale})" : $"{type.Code}({precision})";
        }
        return type.Code;
    }

    /// <inheritdoc />
    public override string ToString() => $"{DisplayName} ({Code}) · {TypeSummary}";
}
