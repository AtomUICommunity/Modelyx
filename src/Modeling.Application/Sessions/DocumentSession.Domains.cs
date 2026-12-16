using Modeling.Domain.Documents;
using Modeling.Domain.Physical;

namespace Modeling.Application.Sessions;

public sealed partial class DocumentSession
{
    /// <summary>与表属性保存共用一次撤销。本模型的两列共用域，跨模型仅导入类型快照，禁止写回外部文档。</summary>
    private static void BindColumnDomain(ModelDocument doc, Column target, string? sourceTableId, Column definition)
    {
        var source = doc.FindTable(sourceTableId ?? "")?.Columns.FirstOrDefault(c => c.Id == definition.Id);
        if (sourceTableId != null && source == null) throw new InvalidOperationException("来源列已被删除，请重新选择。");
        var domain = source?.DomainId is { } id ? doc.Domains.SingleOrDefault(d => d.Id == id) : null;
        if (domain == null)
        {
            var code = definition.Code;
            for (int i = 2; doc.Domains.Any(d => string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase)); i++)
                code = $"{definition.Code}_{i}";
            domain = new DataDomain
            {
                Code = code, DisplayName = definition.DisplayName, LogicalType = definition.LogicalType,
                Length = definition.Length, Precision = definition.Precision, Scale = definition.Scale,
                RawDataType = definition.DialectTypeOverride, RawTypeDialect = doc.TargetDialect
            };
            domain.RawTypeSignature = domain.GetTypeSignature();
            doc.Domains.Add(domain);
            if (source != null) source.DomainId = domain.Id;
        }
        target.DomainId = domain.Id;
        target.LogicalType = domain.LogicalType;
        target.Length = domain.Length;
        target.Precision = domain.Precision;
        target.Scale = domain.Scale;
        target.DialectTypeOverrides.Clear();
        target.DialectTypeOverride = domain.RawTypeDialect == doc.TargetDialect ? domain.RawDataType : null;
    }
}
