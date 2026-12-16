namespace Modeling.Application.Reporting;

/// <summary>
/// 表示模型工程文档报表的导出格式。
/// </summary>
public enum ReportFormat
{
    /// <summary>
    /// 通用 Markdown 文档（便于纳入 Git 仓库、Wiki 与评审系统）。
    /// </summary>
    Markdown = 0,

    /// <summary>
    /// 自包含样式表的 HTML 报告（可直接浏览器打开或打印为 PDF）。
    /// </summary>
    Html = 1,

    /// <summary>
    /// 标准 RTF 富文本文档（可直接用 Microsoft Word / WPS / LibreOffice 打开并二次排版）。
    /// </summary>
    Rtf = 2
}
