namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>管理员为单一成员设置当前文档或根目录以下的文件夹策略。</summary>
public sealed record ModelAccessChange(Guid MemberId, string Permission, bool Folder = false);
