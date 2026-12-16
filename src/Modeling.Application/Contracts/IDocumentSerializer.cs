using Modeling.Domain.Documents;

namespace Modeling.Application.Contracts;

/// <summary>
/// 定义模型文档与带版本号 JSON 文本之间的序列化与反序列化边界，供桌面端与浏览器端共同复用。
/// </summary>
public interface IDocumentSerializer
{
    /// <summary>
    /// 将模型文档序列化为格式化、确定性的 JSON 字符串（包含 <c>schemaVersion</c>）。
    /// </summary>
    /// <param name="document">待序列化的模型文档。</param>
    /// <returns>编码后的 JSON 文本。</returns>
    string SerializeToJson(ModelDocument document);

    /// <summary>
    /// 从 JSON 字符串解析模型文档，执行两遍对象索引构建、版本迁移与引用完整性诊断。
    /// </summary>
    /// <param name="json">待解析的 JSON 文档文本。</param>
    /// <returns>包含文档对象与诊断信息的加载结果。</returns>
    DocumentLoadResult DeserializeFromJson(string json);
}
