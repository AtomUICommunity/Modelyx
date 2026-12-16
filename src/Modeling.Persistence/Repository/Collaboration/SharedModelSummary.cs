namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>团队模型目录中的名称与最新版本。</summary>
/// <param name="Id">团队仓库中稳定的模型标识。</param>
/// <param name="Name">最新版的模型名称。</param>
/// <param name="Version">从 1 开始的提交序号。</param>
/// <param name="RelativePath">共享目录内的文件路径；既有无目录记录为空。</param>
public sealed record SharedModelSummary(string Id, string Name, int Version, string? RelativePath = null)
{
    /// <summary>显示模型名称及仓库版本，便于在列表区分同名模型。</summary>
    public string Label => $"{Name}  ·  v1.{Version}";
}
