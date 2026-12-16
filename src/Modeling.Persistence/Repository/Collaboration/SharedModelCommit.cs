namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>来自已登录成员的模型提交，提交者身份由服务端会话确定。</summary>
/// <param name="BaseVersion">编辑基线，首次提交使用 0。</param>
/// <param name="Message">供历史记录显示的提交说明。</param>
/// <param name="DocumentJson">当前编辑内容的模型 JSON。</param>
/// <param name="RelativePath">共享目录内的文件路径；既有无目录记录为空。</param>
public sealed record SharedModelCommit(int BaseVersion, string? Message, string? DocumentJson, string? RelativePath = null);
