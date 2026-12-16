using Modeling.Application.Diagnostics;
using Modeling.Domain.Documents;

namespace Modeling.Application.Contracts;

/// <summary>
/// 表示 PDM XML 导入操作的输出结果，包含转换后的模型文档、统计计数和兼容性诊断报告。
/// </summary>
public sealed class PdmImportResult
{
    /// <summary>
    /// 初始化 PDM 导入结果实例。
    /// </summary>
    public PdmImportResult()
    {
    }

    /// <summary>
    /// 获取或设置解析转换得到的内部模型文档；若 XML 无法解析则为 <c>null</c>。
    /// </summary>
    public ModelDocument? Document { get; set; }

    /// <summary>
    /// 获取或设置两遍解析过程中收集的全部兼容性诊断（未知元素、悬空引用、类型映射损失、外部快捷方式等）。
    /// </summary>
    public List<ModelDiagnostic> Diagnostics { get; set; } = [];

    /// <summary>
    /// 获取或设置成功导入的物理表数量。
    /// </summary>
    public int ImportedTableCount { get; set; }

    /// <summary>
    /// 获取或设置成功导入的列数量。
    /// </summary>
    public int ImportedColumnCount { get; set; }

    /// <summary>
    /// 获取或设置成功导入的外键引用数量。
    /// </summary>
    public int ImportedForeignKeyCount { get; set; }

    /// <summary>
    /// 获取或设置成功导入的物理图纸数量。
    /// </summary>
    public int ImportedDiagramCount { get; set; }

    /// <summary>
    /// 获取或设置成功导入的图形符号数量（表符号与连线符号之和）。
    /// </summary>
    public int ImportedSymbolCount { get; set; }
}
