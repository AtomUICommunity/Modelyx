using System.Globalization;
using System.Text.RegularExpressions;

namespace Modeling.Workbench.Canvas;

/// <summary>按当前图纸和分页解析 打印文字变量。</summary>
/// <param name="HeaderTemplate">包含固定文字和变量的页眉。</param>
/// <param name="FooterTemplate">包含固定文字和变量的页脚。</param>
/// <param name="PageNumberTemplate">展开 <c>%PAGE%</c> 时使用的页码格式。</param>
/// <param name="DiagramName">当前图纸的显示名称。</param>
/// <param name="ModelName">模型的显示名称。</param>
/// <param name="PackageName">当前图纸所属包的名称。</param>
/// <param name="Location">宿主能提供的模型路径或文件名。</param>
/// <param name="Module">当前模型类型的简称。</param>
/// <param name="Timestamp">本次预览和导出共享的本地时间。</param>
public sealed partial record DiagramPrintPageText(string HeaderTemplate, string FooterTemplate, string PageNumberTemplate,
    string DiagramName, string ModelName, string PackageName, string Location, string Module, DateTimeOffset Timestamp)
{
    /// <summary>为图纸中的某一页生成页眉和页脚，选页时保留原始页号。</summary>
    /// <param name="plan">包含整个打印网格的分页计划。</param>
    /// <param name="page">从 1 开始的原始页号。</param>
    /// <returns>本页用于预览和文件输出的两段文字。</returns>
    public (string Header, string Footer) Format(DiagramPrintPlan plan, int page)
    {
        string header = HeaderTemplate.Length == 0 ? string.Empty : PrintVariablePattern().Replace(HeaderTemplate, ResolveHeaderVariable);
        string footer = FooterTemplate.Length == 0 ? string.Empty : PrintVariablePattern().Replace(FooterTemplate, ResolveHeaderVariable);
        return (header, footer);

        string ResolveHeaderVariable(Match match) => match.Value.ToUpperInvariant() switch
        {
            "%DATE%" => Timestamp.ToString("d", CultureInfo.CurrentCulture),
            "%TIME%" => Timestamp.ToString("t", CultureInfo.CurrentCulture),
            "%PAGE%" => FormatPageNumber(plan, page),
            "%TOTALPAGE%" => plan.PageCount.ToString(CultureInfo.CurrentCulture),
            "%DIAGRAM%" => DiagramName,
            "%LOCATION%" => Location,
            "%MODEL%" => ModelName,
            "%PACKAGE%" => PackageName,
            "%MODULE%" => Module,
            "%APPNAME%" => "Modelyx",
            _ => match.Value
        };
    }

    /// <summary>展开页码模板里的原页编号、行号和列号。</summary>
    /// <param name="plan">当前图纸的打印网格。</param>
    /// <param name="page">从 1 开始的原页号。</param>
    /// <returns>替换页眉或页脚中 <c>%PAGE%</c> 的文字。</returns>
    private string FormatPageNumber(DiagramPrintPlan plan, int page)
    {
        if (PageNumberTemplate.Length == 0)
        {
            return page.ToString(CultureInfo.CurrentCulture);
        }

        int index = page - 1;
        return PrintVariablePattern().Replace(PageNumberTemplate, match => match.Value.ToUpperInvariant() switch
        {
            "%NUMBER%" => page.ToString(CultureInfo.CurrentCulture),
            "%ROW%" => (index / plan.Columns + 1).ToString(CultureInfo.CurrentCulture),
            "%COLUMN%" => (index % plan.Columns + 1).ToString(CultureInfo.CurrentCulture),
            _ => match.Value
        });
    }

    /// <summary>匹配百分号界定的源文件变量，保留普通百分号及未知变量。</summary>
    [GeneratedRegex("%[A-Za-z]+%")]
    private static partial Regex PrintVariablePattern();
}
