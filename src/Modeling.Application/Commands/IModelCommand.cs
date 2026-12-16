using Modeling.Domain.Documents;

namespace Modeling.Application.Commands;

/// <summary>
/// 定义作用于模型文档的可撤销编辑命令契约，确保单次交互、删除确认及批量导入均可整体回退与重做。
/// </summary>
public interface IModelCommand
{
    /// <summary>
    /// 获取面向用户显示的命令中文摘要（用于撤销/重做提示）。
    /// </summary>
    string Description { get; }

    /// <summary>
    /// 在目标文档上正向执行或重做本命令，返回执行后的文档状态。
    /// </summary>
    /// <param name="currentDocument">执行前的当前模型文档。</param>
    /// <returns>应用本命令变更后的模型文档。</returns>
    ModelDocument Execute(ModelDocument currentDocument);

    /// <summary>
    /// 撤销本命令产生的所有变更，恢复到执行前的文档状态。
    /// </summary>
    /// <param name="currentDocument">撤销前的当前模型文档。</param>
    /// <returns>撤销后恢复的模型文档。</returns>
    ModelDocument Undo(ModelDocument currentDocument);
}
