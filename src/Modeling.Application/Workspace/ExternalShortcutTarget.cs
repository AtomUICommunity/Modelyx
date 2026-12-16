namespace Modeling.Application.Workspace;

/// <summary>
/// 表示跨模型外部快捷方式（External Shortcut）解析后的真实目标对象定位信息。
/// </summary>
public sealed class ExternalShortcutTarget
{
    /// <summary>
    /// 初始化外部快捷方式解析目标实例。
    /// </summary>
    /// <param name="targetDocumentId">目标所属文档稳定标识。</param>
    /// <param name="targetDocumentName">目标所属文档名称。</param>
    /// <param name="targetObjectId">目标对象稳定标识。</param>
    /// <param name="targetObjectName">目标对象显示名称。</param>
    /// <param name="targetObjectKind">目标对象种类（Table / Entity / Process / Classifier 等）。</param>
    /// <param name="targetFilePath">可选目标文件路径。</param>
    public ExternalShortcutTarget(
        string targetDocumentId,
        string targetDocumentName,
        string targetObjectId,
        string targetObjectName,
        string targetObjectKind,
        string? targetFilePath = null)
    {
        TargetDocumentId = targetDocumentId;
        TargetDocumentName = targetDocumentName;
        TargetObjectId = targetObjectId;
        TargetObjectName = targetObjectName;
        TargetObjectKind = targetObjectKind;
        TargetFilePath = targetFilePath;
    }

    /// <summary>获取目标所属文档稳定标识。</summary>
    public string TargetDocumentId { get; }

    /// <summary>获取目标所属文档显示名称。</summary>
    public string TargetDocumentName { get; }

    /// <summary>获取目标对象稳定标识。</summary>
    public string TargetObjectId { get; }

    /// <summary>获取目标对象显示名称。</summary>
    public string TargetObjectName { get; }

    /// <summary>获取目标对象类别名称。</summary>
    public string TargetObjectKind { get; }

    /// <summary>获取目标模型所在本地文件路径（若可定位）。</summary>
    public string? TargetFilePath { get; }
}
