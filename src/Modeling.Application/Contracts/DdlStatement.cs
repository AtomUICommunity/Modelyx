namespace Modeling.Application.Contracts;

/// <summary>
/// 表示 DDL 生成计划中的单条有序 SQL 语句单元，便于分步预览与定位源模型对象。
/// </summary>
public sealed class DdlStatement
{
    /// <summary>
    /// 初始化 DDL 语句单元。
    /// </summary>
    public DdlStatement()
    {
    }

    /// <summary>
    /// 使用核心属性初始化 DDL 语句单元。
    /// </summary>
    /// <param name="category">语句所属阶段类别（如 Schema、Table、Index、ForeignKey、Comment）。</param>
    /// <param name="title">面向用户显示的语句标题。</param>
    /// <param name="sql">完整的 SQL 语句正文。</param>
    /// <param name="targetObjectId">可选的关联模型对象稳定标识。</param>
    public DdlStatement(string category, string title, string sql, string? targetObjectId = null)
    {
        Category = category;
        Title = title;
        Sql = sql;
        TargetObjectId = targetObjectId;
    }

    /// <summary>
    /// 获取或设置语句阶段类别（例如 <c>Schema</c>、<c>Table</c>、<c>Index</c>、<c>ForeignKey</c>、<c>Comment</c>）。
    /// </summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置语句摘要标题。
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置可直接执行的 SQL 文本。
    /// </summary>
    public string Sql { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置生成该语句的模型对象稳定标识。
    /// </summary>
    public string? TargetObjectId { get; set; }

    /// <summary>用于脚本分段标题的物理对象名称。</summary>
    public string? ObjectName { get; set; }
}
