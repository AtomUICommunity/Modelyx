using Modeling.Domain.Documents;

namespace Modeling.Application.CodeGen;

/// <summary>
/// 定义 XML Schema（W3C XSD 1.0/1.1）规范文档生成器契约，支持从 XSM 模型或 PDM 物理表自动生成 `.xsd` 文件。
/// </summary>
public interface IXsdSchemaGenerator
{
    /// <summary>
    /// 基于文档的 XSM 节点（或当 XSM 为空时自动基于 PDM 物理表）生成标准 W3C XML Schema（`.xsd`）文本。
    /// </summary>
    /// <param name="document">待生成 XSD 的多模型文档。</param>
    /// <param name="targetNamespace">可选目标命名空间 URI。</param>
    /// <returns>格式化的 XSD XML 字符串。</returns>
    string GenerateXsd(ModelDocument document, string targetNamespace = "urn:modelyx:enterprise:schema");
}
