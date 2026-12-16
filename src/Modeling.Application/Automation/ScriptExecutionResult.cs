namespace Modeling.Application.Automation;

/// <summary>
/// 表示跨平台模型自动化脚本单次执行的输出与变更统计结果。
/// </summary>
public sealed class ScriptExecutionResult
{
    /// <summary>
    /// 初始化脚本执行结果实例。
    /// </summary>
    public ScriptExecutionResult()
    {
    }

    /// <summary>获取或设置脚本是否成功完成执行。</summary>
    public bool Success { get; set; }

    /// <summary>获取或设置脚本对模型执行的变更操作次数。</summary>
    public int ModifiedCount { get; set; }

    /// <summary>获取或设置脚本控制台输出日志行集合。</summary>
    public List<string> OutputLines { get; set; } = [];

    /// <summary>获取或设置执行失败时的错误位置与详细原因。</summary>
    public string? ErrorMessage { get; set; }
}
