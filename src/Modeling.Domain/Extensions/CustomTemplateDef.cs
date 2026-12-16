namespace Modeling.Domain.Extensions;

/// <summary>
/// 表示用户可编辑的 GTL 风格自定义生成模板（对应 Generation Template Language 模板脚本）。
/// </summary>
public sealed class CustomTemplateDef
{
    /// <summary>初始化自定义生成模板实例。</summary>
    public CustomTemplateDef()
    {
    }

    /// <summary>获取或设置模板唯一标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置模板名称（如“C# EF Core 实体模板”或“OpenAPI Schema 模板”）。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>获取或设置输出目标文件扩展名（如 <c>.cs</c>、<c>.sql</c>、<c>.yaml</c>）。</summary>
    public string OutputExtension { get; set; } = ".txt";

    /// <summary>获取或设置模板正文（支持 <c>%ModelName%</c>、<c>.foreach_item(Tables)</c>、<c>%Code%</c>、<c>%Name%</c>、<c>.foreach_item(Columns)</c>、<c>%DataType%</c> 等语法）。</summary>
    public string TemplateBody { get; set; } = string.Empty;

    /// <summary>创建当前模板定义的深拷贝。</summary>
    /// <returns>独立副本。</returns>
    public CustomTemplateDef Clone()
    {
        return new CustomTemplateDef
        {
            Id = Id,
            Name = Name,
            OutputExtension = OutputExtension,
            TemplateBody = TemplateBody
        };
    }
}
