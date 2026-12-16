namespace Modeling.Domain.BusinessProcess;

/// <summary>
/// 表示业务流程模型（BPM）中的组织单元泳道（Swimlane / OrganizationUnit），用于按角色或部门划分流程职责边界。
/// </summary>
public sealed class BpmLane
{
    /// <summary>
    /// 初始化业务流程泳道实例。
    /// </summary>
    public BpmLane()
    {
    }

    /// <summary>
    /// 获取或设置泳道的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置泳道对应的组织角色或部门显示名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置泳道编码标识。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置泳道在流程图画布上的左上角 X 坐标（逻辑像素）。
    /// </summary>
    public double X { get; set; } = 32;

    /// <summary>
    /// 获取或设置泳道在流程图画布上的左上角 Y 坐标（逻辑像素）。
    /// </summary>
    public double Y { get; set; } = 32;

    /// <summary>
    /// 获取或设置泳道总宽度（逻辑像素）。
    /// </summary>
    public double Width { get; set; } = 1040;

    /// <summary>
    /// 获取或设置泳道总高度（逻辑像素）。
    /// </summary>
    public double Height { get; set; } = 176;

    /// <summary>
    /// 获取或设置泳道标题区强调色（十六进制 RGB）。
    /// </summary>
    public string AccentColor { get; set; } = "#1677FF";

    /// <summary>组织角色的源文件构造型，如 Pool、Lane 或 Participant。</summary>
    public string? Stereotype { get; set; }

    /// <summary>所属包或流程标识。</summary>
    public string? OwnerId { get; set; }

    /// <summary>
    /// 创建当前业务流程泳道的深拷贝副本。
    /// </summary>
    /// <returns>独立泳道副本。</returns>
    public BpmLane Clone()
    {
        return new BpmLane
        {
            Stereotype = Stereotype,
            OwnerId = OwnerId,
            Id = Id,
            Name = Name,
            Code = Code,
            X = X,
            Y = Y,
            Width = Width,
            Height = Height,
            AccentColor = AccentColor
        };
    }
}
