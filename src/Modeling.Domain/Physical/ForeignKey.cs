using Modeling.Domain.Shared;

namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理表之间的外键引用约束，支持单列、复合列以及跨表循环外键建模。
/// </summary>
public sealed class ForeignKey
{
    /// <summary>
    /// 初始化外键引用对象实例。
    /// </summary>
    public ForeignKey()
    {
    }

    /// <summary>
    /// 获取或设置外键的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置外键在界面与文档中的显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置生成 DDL 时使用的数据库约束名（例如 <c>FK_OrderItems_Orders</c>）。
    /// </summary>
    public string ConstraintName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置被引用父表的稳定标识。
    /// </summary>
    public string ParentTableId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置发起引用的子表稳定标识。
    /// </summary>
    public string ChildTableId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置所引用父表候选键（主键或唯一约束）的稳定标识，引用目标必须具备唯一性。
    /// </summary>
    public string TargetKeyId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置所引用父表唯一索引的稳定标识（当外键直接引用父表唯一物理索引而非候选键时使用）。
    /// </summary>
    public string? TargetIndexId { get; set; }

    /// <summary>
    /// 获取或设置顺序明确的父子列配对列表，顺序须与目标键列顺序对应。
    /// </summary>
    public List<ForeignKeyColumnPair> ColumnPairs { get; set; } = [];

    /// <summary>引用规定的每个父记录对应的子记录数量，如 1..n。为空时根据子表唯一键推导；保留源文件文本以支持无损写回。</summary>
    public string? ChildCardinality { get; set; }

    /// <summary>
    /// 获取或设置父表键值更新时的引用完整性动作规则。
    /// </summary>
    public ReferentialAction UpdateAction { get; set; } = ReferentialAction.NoAction;

    /// <summary>
    /// 获取或设置父表记录删除时的引用完整性动作规则。
    /// </summary>
    public ReferentialAction DeleteAction { get; set; } = ReferentialAction.NoAction;

    /// <summary>
    /// 获取或设置外键关系的业务注释说明。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置由逻辑关系转换或 PDM 导入生成时的原始对象标识。
    /// </summary>
    public string? SourceObjectId { get; set; }

    /// <summary>定义该引用的物理包标识，独立于父表和子表所在位置。</summary>
    public string? PackageId { get; set; }

    /// <summary>原生引用仅定义表间关系，没有指定连接列。</summary>
    public bool UnmappedReference { get; set; }

    /// <summary>
    /// 创建当前外键引用及其列配对集合的深拷贝副本。
    /// </summary>
    /// <returns>与当前外键数据一致的独立副本。</returns>
    public ForeignKey Clone()
    {
        return new ForeignKey
        {
            Id = Id,
            PackageId = PackageId,
            UnmappedReference = UnmappedReference,
            DisplayName = DisplayName,
            ConstraintName = ConstraintName,
            ParentTableId = ParentTableId,
            ChildTableId = ChildTableId,
            TargetKeyId = TargetKeyId,
            TargetIndexId = TargetIndexId,
            ChildCardinality = ChildCardinality,
            ColumnPairs = ColumnPairs.Select(pair => pair.Clone()).ToList(),
            UpdateAction = UpdateAction,
            DeleteAction = DeleteAction,
            Comment = Comment,
            SourceObjectId = SourceObjectId
        };
    }
}
