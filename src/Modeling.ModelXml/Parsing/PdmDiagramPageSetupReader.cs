using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Modeling.Domain.Diagrams;

namespace Modeling.ModelXml.Parsing;

/// <summary>从物理图纸元素读取独立的打印页设置。</summary>
internal static partial class PdmDiagramPageSetupReader
{
    /// <summary>读取原图的纸张尺寸、边距、页分隔线和各段打印文字模板。</summary>
    /// <param name="element">原始物理图纸元素。</param>
    /// <returns>可用的打印页设置。历史文件未提供任何设置时为空。</returns>
    public static DiagramPageSetup? Read(XElement element)
    {
        int[]? paper = ReadValues(PaperSizePattern(), PdmXmlNamespaces.GetAttributeText(element, "PaperSize"));
        if (paper is [0, _] or [_, 0])
        {
            paper = null;
        }

        int[]? margins = ReadValues(PageMarginsPattern(), PdmXmlNamespaces.GetAttributeText(element, "PageMargins"));
        DiagramPageMargins? pageMargins = margins is [int left, int top, int right, int bottom]
            ? new DiagramPageMargins(left, top, right, bottom)
            : null;
        bool? isLandscape = PdmXmlNamespaces.GetAttributeText(element, "PageOrientation")?.Trim() switch
        {
            "1" => false,
            "2" => true,
            _ => null
        };
        bool? showDelimiters = ReadPageDelimiter(PdmXmlNamespaces.GetAttributeText(element, "DisplayPreferences"));
        XNamespace attributes = PdmXmlNamespaces.AttributeNs;
        // 保留开头和结尾的空格，打印模板可能用它们排版。
        string? header = element.Element(attributes + "PageHeaderTemplate")?.Value;
        string? footer = element.Element(attributes + "PageFooterTemplate")?.Value;
        string? pageNumber = element.Element(attributes + "PageNumberTemplate")?.Value;

        return paper is null && pageMargins is null && isLandscape is null && showDelimiters is null
            && header is null && footer is null && pageNumber is null
            ? null
            : new DiagramPageSetup(paper?[0], paper?[1], isLandscape, pageMargins, showDelimiters)
            {
                HeaderTemplate = header,
                FooterTemplate = footer,
                PageNumberTemplate = pageNumber
            };
    }

    /// <summary>按源文件元组格式读取非负整数，忽略形状不符或溢出的属性。</summary>
    /// <param name="pattern">匹配完整元组及其中数字的表达式。</param>
    /// <param name="value">原始 XML 属性文本。</param>
    /// <returns>按原文件次序排列的数值，无有效输入时为空。</returns>
    private static int[]? ReadValues(Regex pattern, string? value)
    {
        if (value is null || pattern.Match(value.Trim()) is not { Success: true } match)
        {
            return null;
        }

        CaptureCollection captures = match.Groups["number"].Captures;
        int[] values = new int[captures.Count];
        for (int i = 0; i < values.Length; i++)
        {
            if (!int.TryParse(captures[i].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out values[i]))
            {
                return null;
            }
        }
        return values;
    }

    /// <summary>读取显示首选项中通用分组的页分隔线开关。</summary>
    /// <param name="preferences">包含分组和键值对的原始显示首选项文本。</param>
    /// <returns>显式设置的开关值，缺省或无法识别时为空。</returns>
    private static bool? ReadPageDelimiter(string? preferences)
    {
        if (preferences is null)
        {
            return null;
        }

        using StringReader reader = new(preferences);
        bool inGeneralSection = false;
        while (reader.ReadLine() is string rawLine)
        {
            string line = rawLine.Trim();
            if (line.StartsWith('['))
            {
                inGeneralSection = line.Equals(@"[DisplayPreferences\General]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            int equals = line.IndexOf('=');
            if (inGeneralSection && equals >= 0 && line[..equals].TrimEnd().Equals("Show Page Delimiter", StringComparison.OrdinalIgnoreCase))
            {
                string setting = line[(equals + 1)..].Trim();
                if (setting.Equals("Yes", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                if (setting.Equals("No", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                return null;
            }
        }
        return null;
    }

    /// <summary>匹配纸张宽度和高度的元组。</summary>
    [GeneratedRegex(@"^\(\s*(?<number>[0-9]+)\s*,\s*(?<number>[0-9]+)\s*\)$")]
    private static partial Regex PaperSizePattern();

    /// <summary>匹配左上、右下边距的两个元组。</summary>
    [GeneratedRegex(@"^\(\s*\(\s*(?<number>[0-9]+)\s*,\s*(?<number>[0-9]+)\s*\)\s*,\s*\(\s*(?<number>[0-9]+)\s*,\s*(?<number>[0-9]+)\s*\)\s*\)$")]
    private static partial Regex PageMarginsPattern();
}
