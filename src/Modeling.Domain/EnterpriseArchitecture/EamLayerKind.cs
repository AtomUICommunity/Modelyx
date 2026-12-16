namespace Modeling.Domain.EnterpriseArchitecture;

/// <summary>
/// 表示企业架构模型（EAM）中的分层类型（业务层、应用层、数据层、技术基础设施层）。
/// </summary>
public enum EamLayerKind
{
    /// <summary>业务能力与组织层。</summary>
    Business = 0,

    /// <summary>应用系统与微服务层。</summary>
    Application = 1,

    /// <summary>数据资产与主题域层。</summary>
    Data = 2,

    /// <summary>技术平台与服务器基础设施层。</summary>
    Technology = 3
}
