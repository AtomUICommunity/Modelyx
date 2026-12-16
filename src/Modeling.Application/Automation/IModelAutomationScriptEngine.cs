using Modeling.Application.Sessions;

namespace Modeling.Application.Automation;

/// <summary>
/// 定义跨平台模型自动化脚本执行引擎契约（替代仅限 Windows COM 的 VBScript 自动化），支持在单步可撤销事务内批量创建与改造模型对象。
/// </summary>
public interface IModelAutomationScriptEngine
{
    /// <summary>
    /// 在指定文档会话中执行自动化脚本，所有写操作合并为单步可撤销变更并输出控制台日志。
    /// </summary>
    /// <param name="session">目标文档会话。</param>
    /// <param name="script">自动化脚本文本。</param>
    /// <returns>包含输出日志与修改计数的执行结果。</returns>
    ScriptExecutionResult Execute(DocumentSession session, string script);
}
