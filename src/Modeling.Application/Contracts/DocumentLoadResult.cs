using Modeling.Application.Diagnostics;
using Modeling.Domain.Documents;

namespace Modeling.Application.Contracts;

/// <summary>
/// 表示加载模型文档的结果，包含反序列化后的文档对象、版本兼容性标记及诊断清单。
/// </summary>
public sealed class DocumentLoadResult
{
    /// <summary>
    /// 初始化文档加载结果实例。
    /// </summary>
    public DocumentLoadResult()
    {
    }

    /// <summary>
    /// 获取或设置成功加载后的模型文档；若格式严重损坏无法恢复则为 <c>null</c>。
    /// </summary>
    public ModelDocument? Document { get; set; }

    /// <summary>
    /// 获取或设置源文件是否高于当前程序支持的最大架构版本号。
    /// </summary>
    public bool IsFutureSchemaVersion { get; set; }

    /// <summary>
    /// 获取或设置加载与绑定引用过程中收集的诊断信息列表。
    /// </summary>
    public List<ModelDiagnostic> Diagnostics { get; set; } = [];
}
