namespace Modeling.Domain.ObjectOriented;

/// <summary>
/// 表示 UML 分类器中的方法/操作成员。
/// </summary>
public sealed class OomOperation
{
    /// <summary>
    /// 初始化 UML 方法成员实例。
    /// </summary>
    public OomOperation()
    {
    }

    /// <summary>
    /// 获取或设置操作方法的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置方法名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置返回值类型名称（默认 <c>void</c>）。
    /// </summary>
    public string ReturnType { get; set; } = "void";

    /// <summary>
    /// 获取或设置参数列表签名（例如 <c>long orderId, CancellationToken ct</c>）。
    /// </summary>
    public string ParametersSignature { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置方法访问可见性。
    /// </summary>
    public OomVisibility Visibility { get; set; } = OomVisibility.Public;

    /// <summary>
    /// 获取或设置是否为抽象方法。
    /// </summary>
    public bool IsAbstract { get; set; }

    /// <summary>
    /// 获取或设置是否为静态方法。
    /// </summary>
    public bool IsStatic { get; set; }

    /// <summary>
    /// 获取或设置方法注释说明。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前 UML 方法成员的深拷贝副本。
    /// </summary>
    /// <returns>独立方法副本。</returns>
    public OomOperation Clone()
    {
        return new OomOperation
        {
            Id = Id,
            Name = Name,
            ReturnType = ReturnType,
            ParametersSignature = ParametersSignature,
            Visibility = Visibility,
            IsAbstract = IsAbstract,
            IsStatic = IsStatic,
            Comment = Comment
        };
    }
}
