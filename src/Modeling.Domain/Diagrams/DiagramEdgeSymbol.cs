namespace Modeling.Domain.Diagrams;

/// <summary>
/// 表示图纸上两个通用节点符号之间的连线符号（用于 CDM/LDM 关系与继承、BPM 流程流转、UML 关系及项目依赖）。
/// </summary>
public sealed class DiagramEdgeSymbol
{
    /// <summary>
    /// 初始化通用连线符号实例。
    /// </summary>
    public DiagramEdgeSymbol()
    {
    }

    /// <summary>
    /// 获取或设置连线符号自身的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置所绑定的底层关系对象稳定标识。
    /// </summary>
    public string ModelRelationId { get; set; } = string.Empty;

    /// <summary>继承分支图符所引用的原生 InheritanceLink 标识，区别于整组继承的标识。</summary>
    public string? NativeInheritanceLinkId { get; set; }

    /// <summary>
    /// 获取或设置连线起点节点符号稳定标识。
    /// </summary>
    public string SourceNodeSymbolId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置连线终点节点符号稳定标识。
    /// </summary>
    public string TargetNodeSymbolId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置连线记法样式标识（如 <c>CdmRelation</c>、<c>Inheritance</c>、<c>BpmFlow</c>、<c>BpmResourceFlow</c>、<c>UmlInheritance</c>、<c>UmlRealization</c>、<c>UmlComposition</c>、<c>UmlAggregation</c>、<c>UmlAssociation</c>、<c>ProjectDependency</c>）。
    /// </summary>
    public string StyleKind { get; set; } = "Association";

    /// <summary>原生时序消息是否采用虚线。非原生时序消息为空。</summary>
    public bool? SequenceMessageDashed { get; set; }

    /// <summary>
    /// 获取或设置中点显示标签。
    /// </summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置起点端基数或多重性标注（例如 <c>0..*</c>、<c>1</c>）。
    /// </summary>
    public string SourceCardinality { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置终点端基数或多重性标注（例如 <c>1..*</c>、<c>1..1</c>）。
    /// </summary>
    public string TargetCardinality { get; set; } = string.Empty;

    /// <summary>逻辑自引用的起点是否承担父角色。父子绑定到同一实体时无法仅凭对象标识区分，工作台新建的外键从子端起笔。</summary>
    public bool LogicalSourceIsParent { get; set; }

    /// <summary>
    /// 获取或设置可选手工折线转折点列表。
    /// </summary>
    public List<DiagramPoint> BendPoints { get; set; } = [];

    /// <summary>
    /// 获取或设置连线在起点图形上的精确连接锚点坐标（保留源文件 端点布局；为空时由画布自动计算）。
    /// </summary>
    public DiagramPoint? SourceAnchor { get; set; }

    /// <summary>
    /// 获取或设置连线在终点图形上的精确连接锚点坐标（保留源文件 端点布局；为空时由画布自动计算）。
    /// </summary>
    public DiagramPoint? TargetAnchor { get; set; }

    /// <summary>当前 BPM 连线使用的源文件符号类。</summary>
    public string? NativeSymbolType { get; set; }

    /// <summary>源文件子流程或泳道中的直接父图符标识。</summary>
    public string? ParentSymbolId { get; set; }

    /// <summary>
    /// 创建当前通用连线符号的深拷贝副本。
    /// </summary>
    /// <returns>独立连线符号副本。</returns>
    public DiagramEdgeSymbol Clone()
    {
        return new DiagramEdgeSymbol
        {
            NativeSymbolType = NativeSymbolType,
            ParentSymbolId = ParentSymbolId,
            Id = Id,
            ModelRelationId = ModelRelationId,
            NativeInheritanceLinkId = NativeInheritanceLinkId,
            SourceNodeSymbolId = SourceNodeSymbolId,
            TargetNodeSymbolId = TargetNodeSymbolId,
            StyleKind = StyleKind,
            SequenceMessageDashed = SequenceMessageDashed,
            Label = Label,
            SourceCardinality = SourceCardinality,
            TargetCardinality = TargetCardinality,
            LogicalSourceIsParent = LogicalSourceIsParent,
            BendPoints = BendPoints.Select(p => p.Clone()).ToList(),
            SourceAnchor = SourceAnchor?.Clone(),
            TargetAnchor = TargetAnchor?.Clone()
        };
    }
}
