using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.Physical;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示表属性“触发器”页签中单条触发器的可编辑草稿。
/// </summary>
public sealed partial class TablePropertyTriggerViewModel : ObservableObject
{
    private readonly DatabaseTrigger _original;

    /// <summary>
    /// 基于现有或新建的触发器模型初始化草稿视图模型。
    /// </summary>
    /// <param name="trigger">触发器领域对象。</param>
    public TablePropertyTriggerViewModel(DatabaseTrigger trigger)
    {
        _original = trigger.Clone();
        Id = trigger.Id;
        _name = trigger.Name;
        _timing = trigger.Timing;
        _events = trigger.Event;
        _bodySql = trigger.BodySql;
    }

    /// <summary>获取触发器稳定标识。</summary>
    public string Id { get; }

    /// <summary>获取或设置触发器名称。</summary>
    [ObservableProperty] private string _name;

    /// <summary>获取或设置触发时机（例如 <c>AFTER</c>、<c>BEFORE</c>、<c>INSTEAD OF</c>）。</summary>
    [ObservableProperty] private string _timing;

    /// <summary>获取或设置触发事件（例如 <c>INSERT, UPDATE</c>）。</summary>
    [ObservableProperty] private string _events;

    /// <summary>获取或设置触发器 SQL 正文。</summary>
    [ObservableProperty] private string _bodySql;

    /// <summary>指示当前草稿相对于打开时的快照是否存在未保存修改。</summary>
    public bool HasChanges => Name != _original.Name
        || Timing != _original.Timing
        || Events != _original.Event
        || BodySql != _original.BodySql;

    /// <summary>
    /// 将当前草稿转换为可提交给文档会话的领域触发器对象。
    /// </summary>
    /// <param name="tableId">所属物理表稳定标识。</param>
    /// <returns>新的 <see cref="DatabaseTrigger"/> 实例。</returns>
    public DatabaseTrigger ToTrigger(string tableId)
    {
        return new DatabaseTrigger
        {
            Id = Id,
            TableId = tableId,
            Name = Name.Trim(),
            Timing = string.IsNullOrWhiteSpace(Timing) ? "AFTER" : Timing.Trim(),
            Event = string.IsNullOrWhiteSpace(Events) ? "INSERT, UPDATE" : Events.Trim(),
            BodySql = BodySql ?? string.Empty
        };
    }
}
