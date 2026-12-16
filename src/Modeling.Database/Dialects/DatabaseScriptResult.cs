using Modeling.Application.Diagnostics;

namespace Modeling.Database.Dialects;

/// <summary>实际脚本生成结果。存在无法完整输出的数据库对象时脚本为空，诊断保留对象标识以供定位。</summary>
/// <param name="FullScript">可交给文件宿主的完整 SQL。</param>
/// <param name="Diagnostics">目标方言在构造 SQL 时产生的问题。</param>
public sealed record DatabaseScriptResult(string FullScript, IReadOnlyList<ModelDiagnostic> Diagnostics);
