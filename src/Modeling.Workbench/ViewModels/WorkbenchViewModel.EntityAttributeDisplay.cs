using Modeling.Domain.Diagrams;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    /// <summary>当前概念或逻辑图纸支持独立配置实体属性列。</summary>
    public bool HasEntityAttributeDisplay => ActiveDiagramKind is DiagramKind.ConceptualEr or DiagramKind.LogicalEr;

    /// <summary>当前实体图纸是否呈现属性的业务名称列，独立于代码列。</summary>
    public bool ShowEntityAttributeNames
    {
        get => CanvasDisplayPreferences.ShowAttributeNames;
        set => UpdateEntityAttributeDisplay(ShowEntityAttributeNames != value, p => p.ShowAttributeNames = value);
    }

    /// <summary>当前实体图纸是否呈现属性的代码列，独立于业务名称列。</summary>
    public bool ShowEntityAttributeCodes
    {
        get => CanvasDisplayPreferences.ShowAttributeCodes;
        set => UpdateEntityAttributeDisplay(ShowEntityAttributeCodes != value, p => p.ShowAttributeCodes = value);
    }

    /// <summary>当前实体图纸是否呈现属性类型以及已定义的长度或精度。</summary>
    public bool ShowEntityAttributeTypes
    {
        get => CanvasDisplayPreferences.ShowDataTypes;
        set => UpdateEntityAttributeDisplay(ShowEntityAttributeTypes != value, p => p.ShowDataTypes = value);
    }

    /// <summary>当前实体图纸是否标记属于主标识符的属性。</summary>
    public bool ShowEntityAttributeKeys
    {
        get => CanvasDisplayPreferences.ShowKeys;
        set => UpdateEntityAttributeDisplay(ShowEntityAttributeKeys != value, p => p.ShowKeys = value);
    }

    /// <summary>当前实体图纸是否用 M 标记模型中设为必填的属性。</summary>
    public bool ShowEntityAttributeMandatory
    {
        get => CanvasDisplayPreferences.ShowNullability;
        set => UpdateEntityAttributeDisplay(ShowEntityAttributeMandatory != value, p => p.ShowNullability = value);
    }

    /// <summary>按文档会话的撤销规则提交当前图纸的显示设置。</summary>
    /// <param name="changed">目标开关是否发生变化，避免绑定刷新产生空操作。</param>
    /// <param name="update">对显示偏好副本的单项修改。</param>
    private void UpdateEntityAttributeDisplay(bool changed, Action<DiagramDisplayPreferences> update)
    {
        if (!changed || !HasEntityAttributeDisplay || ActiveDiagramId is not { } diagramId) return;
        if (!TryBeginModelEdit("调整图纸属性显示")) return;
        var preferences = CanvasDisplayPreferences.Clone();
        update(preferences);
        _session.UpdateDiagramDisplayPreferences(diagramId, preferences);
    }

    /// <summary>按属性的真实定义格式化逻辑类型，避免把数值精度当成字符长度。</summary>
    /// <param name="type">属性定义采用的逻辑数据类型。</param>
    /// <param name="rawType">导入保留的通用类型代码，用于区分 Number 与 Decimal 等别名。</param>
    /// <param name="length">已设置的字符或二进制长度。</param>
    /// <param name="precision">数值总精度。</param>
    /// <param name="scale">定点数的小数位。显式设置为零时也显示。</param>
    /// <returns>适合绘制在属性类型列中的单行文本。</returns>
    private static string FormatEntityAttributeType(LogicalDataType type, string? rawType, int? length, int? precision, int? scale)
    {
        string label = type switch
        {
            LogicalDataType.Decimal when rawType?.StartsWith("N", StringComparison.OrdinalIgnoreCase) == true => "Number",
            LogicalDataType.Decimal when rawType?.StartsWith("M", StringComparison.OrdinalIgnoreCase) == true => "Money",
            LogicalDataType.VarChar => "Variable characters",
            LogicalDataType.NVarChar => "Unicode variable characters",
            LogicalDataType.DateTime => "Date & Time",
            _ => type.ToString()
        };
        int? size = type is LogicalDataType.Decimal or LogicalDataType.Double ? precision ?? length : length;
        if (size is null) return label;
        return type == LogicalDataType.Decimal && scale.HasValue ? $"{label} ({size}, {scale})" : $"{label} ({size})";
    }
}
