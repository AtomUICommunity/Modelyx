using System.Text.Json;
using Modeling.Workbench.ViewModels;
using Modeling.Application.Transform;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.Services.AuditFields;

/// <summary>工作区内各文档共享的个人字段库，保存成功后才替换向导可勾选的定义。</summary>
public sealed class AuditFieldLibrary(IAuditFieldStore store)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _snapshot;

    /// <summary>上一次成功读取或保存的定义，首次使用时为空。</summary>
    public IReadOnlyList<AuditFieldDefinition> Fields { get; private set; } = [];

    /// <summary>维护窗口打开时取得的已提交版本，后续提交以它判断草稿是否过期。</summary>
    internal string? Revision => _snapshot;

    /// <summary>重新读取当前用户的字段库；内容损坏或不可访问时保留现有内容并向维护界面报告。</summary>
    public async Task LoadAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var content = await store.ReadAsync();
            var fields = content is null ? [] : JsonSerializer.Deserialize(content, PreferenceJsonContext.Default.AuditFieldDefinitionArray)
                ?? throw new InvalidDataException("审计字段库内容为空或格式无效。");
            Fields = Normalize(fields);
            _snapshot = content;
        }
        finally { _gate.Release(); }
    }

    /// <summary>校验并保存整份维护草稿。重复代码、非法定义或其他窗口已保存的修改都会阻止本次提交。</summary>
    /// <param name="fields">管理窗口中用户确认的全部字段。</param>
    public Task SaveAsync(IReadOnlyList<AuditFieldDefinition> fields) => SaveAsync(fields, _snapshot);

    /// <summary>仅在维护窗口看到的版本仍有效时提交，即使另一模型已重新加载共享字段库也能检测冲突。</summary>
    /// <param name="fields">用户确认保存的完整草稿。</param>
    /// <param name="expectedRevision">该草稿打开时的存储快照，首次使用为空。</param>
    public async Task SaveAsync(IReadOnlyList<AuditFieldDefinition> fields, string? expectedRevision)
    {
        var normalized = Normalize(fields);
        var content = JsonSerializer.Serialize(normalized.ToArray(), PreferenceJsonContext.Default.AuditFieldDefinitionArray);
        await _gate.WaitAsync();
        try
        {
            if (!await store.TryWriteAsync(expectedRevision, content))
                throw new InvalidOperationException("审计字段库已在其他窗口修改。请重新打开字段库后再保存。");
            Fields = normalized;
            _snapshot = content;
        }
        finally { _gate.Release(); }
    }

    /// <summary>在写入和读回时共用生成器的字段校验，并拒绝无法独立勾选的重复标识。</summary>
    private static IReadOnlyList<AuditFieldDefinition> Normalize(IReadOnlyList<AuditFieldDefinition> fields)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var physical = new List<PhysicalAuditField>();
        foreach (var field in fields)
        {
            if (field is null || string.IsNullOrWhiteSpace(field.Id) || !ids.Add(field.Id))
                throw new InvalidDataException("审计字段缺少唯一标识或标识重复。");
            physical.Add(new(field.Name, field.Code, field.Type, field.IsNullable, Length: field.Length, RawDataType: field.RawDataType, Precision: field.Precision, Scale: field.Scale));
        }
        if (new PhysicalAuditColumnOptions(null, null, physical).Validate() is { } error)
            throw new InvalidDataException(error);
        return fields.Select(f => f with { Name = f.Name.Trim(), Code = f.Code.Trim() }).ToList().AsReadOnly();
    }
}
