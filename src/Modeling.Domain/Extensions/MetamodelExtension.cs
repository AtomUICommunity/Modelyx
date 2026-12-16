namespace Modeling.Domain.Extensions;

/// <summary>
/// 表示元模型扩展定义（对应 <c>.xem</c> Extension），允许为表、列、实体或类附加自定义构造型与扩展属性。
/// </summary>
public sealed class MetamodelExtension
{
    /// <summary>初始化元模型扩展实例。</summary>
    public MetamodelExtension()
    {
    }

    /// <summary>获取或设置扩展唯一标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置扩展包名称（如“企业数据治理扩展 .xem”）。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>获取或设置适用的目标元类（如 <c>Table</c>、<c>Column</c>、<c>Entity</c>、<c>Class</c>）。</summary>
    public string TargetMetaclass { get; set; } = "Table";

    /// <summary>获取或设置扩展构造型标签（如 <c>«PII»</c>、<c>«AggregateRoot»</c>）。</summary>
    public string Stereotype { get; set; } = string.Empty;

    /// <summary>获取或设置自定义扩展属性名（如 <c>DataClassification</c>）。</summary>
    public string AttributeName { get; set; } = string.Empty;

    /// <summary>获取或设置默认扩展属性值（如 <c>Confidential</c>）。</summary>
    public string DefaultValue { get; set; } = string.Empty;

    /// <summary>获取或设置扩展说明。</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>创建当前元模型扩展的深拷贝。</summary>
    /// <returns>独立副本。</returns>
    public MetamodelExtension Clone()
    {
        return new MetamodelExtension
        {
            Id = Id,
            Name = Name,
            TargetMetaclass = TargetMetaclass,
            Stereotype = Stereotype,
            AttributeName = AttributeName,
            DefaultValue = DefaultValue,
            Description = Description
        };
    }
}
