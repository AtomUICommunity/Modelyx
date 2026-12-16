using Modeling.Application.Diff;
using Modeling.Domain.Documents;
using Modeling.Domain.Shared;

namespace Modeling.Application.Contracts;

/// <summary>
/// 定义增量数据库变更迁移脚本（Modify Database / ALTER TABLE）生成器契约。
/// </summary>
public interface IMigrationDdlGenerator
{
    /// <summary>
    /// 基于当前基准模型文档与目标差异结果，生成有序、带数据保护提示的增量 <c>ALTER TABLE</c> / <c>CREATE TABLE</c> / <c>DROP</c> 迁移 SQL 脚本。
    /// </summary>
    /// <param name="currentDocument">当前基准文档。</param>
    /// <param name="diffResult">差异比较结果。</param>
    /// <param name="dialect">目标数据库方言。</param>
    /// <returns>完整增量迁移 SQL 脚本。</returns>
    string GenerateMigrationScript(ModelDocument currentDocument, ModelDiffResult diffResult, DatabaseDialectKind dialect);
}
