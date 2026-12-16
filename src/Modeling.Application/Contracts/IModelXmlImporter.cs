namespace Modeling.Application.Contracts;

/// <summary>
/// 定义 PDM XML 兼容导入器边界，采用命名空间 URI 识别与两遍引用绑定策略。
/// </summary>
public interface IModelXmlImporter
{
    /// <summary>
    /// 从 PDM XML 文本导入物理模型、图纸符号并产出详细兼容性诊断。
    /// </summary>
    /// <param name="xmlContent">PDM XML 文档内容。</param>
    /// <param name="sourceName">来源文件名或标识，用于诊断定位展示。</param>
    /// <returns>包含转换结果与诊断清单的导入结果。</returns>
    PdmImportResult ImportFromXml(string xmlContent, string sourceName);
}
