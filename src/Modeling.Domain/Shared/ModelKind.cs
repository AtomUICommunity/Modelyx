namespace Modeling.Domain.Shared;

/// <summary>
/// 表示数据建模工作台支持的模型类别，覆盖 核心数据、流程、对象与项目模型家族。
/// </summary>
public enum ModelKind
{
    /// <summary>
    /// 物理数据模型（PDM），包含表、列、键、索引、外键、视图、触发器与存储过程。
    /// </summary>
    Physical = 0,

    /// <summary>
    /// 逻辑数据模型（LDM），面向无方言依赖的逻辑实体、属性、标识符、关系与继承。
    /// </summary>
    Logical = 1,

    /// <summary>
    /// 概念数据模型（CDM），包含独立可复用数据项（DataItem）、概念实体、M:N 关系与泛化继承。
    /// </summary>
    Conceptual = 2,

    /// <summary>
    /// 业务流程模型（BPM），包含组织泳道、开始/结束事件、流程活动、决策网关、资源存储与流转连线。
    /// </summary>
    BusinessProcess = 3,

    /// <summary>
    /// 面向对象模型（OOM），包含 UML 类、接口、枚举、属性、方法及继承/实现/聚合/组合关系。
    /// </summary>
    ObjectOriented = 4,

    /// <summary>
    /// 多模型项目（PRJ），管理工作区下多文档及其依赖关系图。
    /// </summary>
    Project = 5,
    /// <summary>XML 模型。</summary>
    XmlSchema = 6,
    /// <summary>企业架构模型。</summary>
    EnterpriseArchitecture = 7,
    /// <summary>需求模型。</summary>
    Requirements = 8,
    /// <summary>数据移动模型。</summary>
    DataMovement = 9
}
