using Modeling.Domain.Physical;

namespace Modeling.Application.Diff;

/// <summary>
/// 表示模型差异预览列表中的单条表或外键变更条目，支持用户逐条勾选并批量合并到当前文档。
/// </summary>
public sealed class ModelDiffItem
{
    /// <summary>
    /// 初始化差异条目实例。
    /// </summary>
    public ModelDiffItem()
    {
    }

    /// <summary>
    /// 获取或设置该差异条目的唯一标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置变更状态（新增、修改、删除、待确认）。
    /// </summary>
    public DiffChangeKind ChangeKind { get; set; } = DiffChangeKind.Modified;

    /// <summary>
    /// 获取或设置差异对象的类别标签（例如 <c>Table</c> 或 <c>ForeignKey</c>）。
    /// </summary>
    public string ObjectKind { get; set; } = "Table";

    /// <summary>
    /// 获取或设置对象在差异列表中的主标题（如 <c>dbo.Orders</c>）。
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置详细差异摘要说明。
    /// </summary>
    public string Summary { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置疑似重命名时的歧义提示信息。
    /// </summary>
    public string? AmbiguityHint { get; set; }

    /// <summary>
    /// 获取或设置用户是否勾选应用该差异条目（待确认与删除条目默认不自动勾选，避免误操作）。
    /// </summary>
    public bool IsSelected { get; set; }

    /// <summary>
    /// 获取或设置当前文档中对应已有对象的稳定标识（新增条目为 <c>null</c>）。
    /// </summary>
    public string? ExistingObjectId { get; set; }

    /// <summary>
    /// 获取或设置当对象类别为表时的来源表快照。
    /// </summary>
    public Table? IncomingTable { get; set; }
    internal bool UseSourceDiagrams { get; set; }

    /// <summary>
    /// 获取或设置当对象类别为外键时的来源外键快照。
    /// </summary>
    public ForeignKey? IncomingForeignKey { get; set; }

    /// <summary>
    /// 获取或设置该对象下的属性级细粒度变更明细列表（支持展开对比与独立差异报告输出）。
    /// </summary>
    public List<DiffPropertyChange> PropertyChanges { get; set; } = [];

    /// <summary>仅用于当前预览的强类型合并操作，不能由导入文件提供。</summary>
    internal Action<Modeling.Domain.Documents.ModelDocument>? ApplyObject { get; set; }

    /// <summary>只有支持逐属性应用的对象才显示属性复选框。</summary>
    public bool SupportsFieldSelection => ObjectKind != "Diagram" && ApplyObject != null && ChangeKind == DiffChangeKind.Modified;
}
