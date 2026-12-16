namespace Modeling.Domain.Glossary;

/// <summary>
/// 表示业务词汇表模型（GLM Glossary）中的标准企业术语，支持将中文显示名一键规范映射为标准英文物理标识符。
/// </summary>
public sealed class GlossaryTerm
{
    /// <summary>初始化业务词汇表术语实例。</summary>
    public GlossaryTerm()
    {
    }

    /// <summary>获取或设置术语唯一标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置标准中文业务术语名称（如“客户”）。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>获取或设置标准英文物理缩写/编码（如 <c>Customer</c> 或 <c>CUST</c>）。</summary>
    public string StandardCode { get; set; } = string.Empty;

    /// <summary>获取或设置同义词（逗号分隔）。</summary>
    public string Synonyms { get; set; } = string.Empty;

    /// <summary>获取或设置术语分类（如“主数据”、“交易”、“财务”）。</summary>
    public string Category { get; set; } = "通用";

    /// <summary>获取或设置术语标准业务定义。</summary>
    public string Definition { get; set; } = string.Empty;

    /// <summary>创建当前词汇表术语的深拷贝。</summary>
    /// <returns>独立副本。</returns>
    public GlossaryTerm Clone()
    {
        return new GlossaryTerm
        {
            Id = Id,
            Name = Name,
            StandardCode = StandardCode,
            Synonyms = Synonyms,
            Category = Category,
            Definition = Definition
        };
    }
}
