namespace Modeling.Domain.Diagrams;

/// <summary>
/// 表示单张建模图纸的显示偏好配置（对应 Display Preferences），控制字段类型、可空性、代码/名称切换、网格、分页线、鹰眼及连线路由风格。
/// </summary>
public sealed class DiagramDisplayPreferences
{
    /// <summary>初始化图纸显示偏好默认值。</summary>
    public DiagramDisplayPreferences()
    {
    }

    /// <summary>获取或设置表/实体卡片是否显示列数据类型。</summary>
    public bool ShowDataTypes { get; set; } = true;

    /// <summary>获取或设置表卡片是否显示可空性标记（M / NULL）。</summary>
    public bool ShowNullability { get; set; } = true;

    /// <summary>获取或设置表卡片是否显示主键/外键徽标（PK / FK）。</summary>
    public bool ShowKeys { get; set; } = true;

    /// <summary>获取或设置 CDM、LDM 图纸的实体属性行是否显示业务名称列。</summary>
    public bool ShowAttributeNames { get; set; } = true;

    /// <summary>获取或设置 CDM、LDM 图纸的实体属性行是否显示代码列。</summary>
    public bool ShowAttributeCodes { get; set; } = true;

    /// <summary>获取或设置是否优先显示物理 Code 而非中文显示名（Name/Code 切换）。</summary>
    public bool DisplayCodeInsteadOfName { get; set; }

    /// <summary>获取或设置是否绘制背景对齐网格。</summary>
    public bool ShowGrid { get; set; } = true;

    /// <summary>获取或设置是否在画布上叠加显示打印分页虚线网格。</summary>
    public bool ShowPageBreaks { get; set; }

    /// <summary>获取或设置是否在画布右下角显示缩略图导航鹰眼（Overview Minimap）。</summary>
    public bool ShowMinimap { get; set; } = true;

    /// <summary>获取或设置连线路由风格（<c>Orthogonal</c> 正交折线 / <c>Direct</c> 直线 / <c>Rounded</c> 平滑曲线）。</summary>
    public string LineRoutingStyle { get; set; } = "Orthogonal";

    /// <summary>当前 ER 图纸的关系线记法。新图纸及未指定记法的文件采用乌鸦脚。</summary>
    public RelationshipNotation RelationshipNotation { get; set; } = RelationshipNotation.CrowFoot;

    /// <summary>创建当前显示偏好的深拷贝。</summary>
    /// <returns>独立副本。</returns>
    public DiagramDisplayPreferences Clone()
    {
        return new DiagramDisplayPreferences
        {
            ShowDataTypes = ShowDataTypes,
            ShowNullability = ShowNullability,
            ShowKeys = ShowKeys,
            ShowAttributeNames = ShowAttributeNames,
            ShowAttributeCodes = ShowAttributeCodes,
            DisplayCodeInsteadOfName = DisplayCodeInsteadOfName,
            ShowGrid = ShowGrid,
            ShowPageBreaks = ShowPageBreaks,
            ShowMinimap = ShowMinimap,
            LineRoutingStyle = LineRoutingStyle,
            RelationshipNotation = RelationshipNotation
        };
    }
}
