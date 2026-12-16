using Modeling.Domain.Documents;

namespace Modeling.Application.Commands;

/// <summary>
/// 基于不可变文档深拷贝快照实现的可撤销命令，保证复杂级联删除、拖拽提交与批量导入的原子撤销与重做。
/// </summary>
public sealed class SnapshotModelCommand : IModelCommand
{
    private readonly ModelDocument _beforeSnapshot;
    private readonly ModelDocument _afterSnapshot;

    /// <summary>
    /// 使用变更前后的完整文档快照初始化快照命令。
    /// </summary>
    /// <param name="description">命令的可读中文说明。</param>
    /// <param name="beforeSnapshot">变更前文档快照（内部会自动深拷贝隔离）。</param>
    /// <param name="afterSnapshot">变更后文档快照（内部会自动深拷贝隔离）。</param>
    public SnapshotModelCommand(string description, ModelDocument beforeSnapshot, ModelDocument afterSnapshot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentNullException.ThrowIfNull(beforeSnapshot);
        ArgumentNullException.ThrowIfNull(afterSnapshot);

        Description = description;
        // 通过深拷贝固化前后状态，避免后续原地编辑污染历史堆栈
        _beforeSnapshot = beforeSnapshot.Clone();
        _afterSnapshot = afterSnapshot.Clone();
    }

    /// <summary>
    /// 获取面向用户展示的命令中文说明。
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// 返回应用变更后的文档独立副本。
    /// </summary>
    /// <param name="currentDocument">执行前的当前文档。</param>
    /// <returns>变更后的文档副本。</returns>
    public ModelDocument Execute(ModelDocument currentDocument)
    {
        return _afterSnapshot.Clone();
    }

    /// <summary>
    /// 返回变更前的文档独立副本以完成精确回退。
    /// </summary>
    /// <param name="currentDocument">撤销前的当前文档。</param>
    /// <returns>变更前的文档副本。</returns>
    public ModelDocument Undo(ModelDocument currentDocument)
    {
        return _beforeSnapshot.Clone();
    }
}
