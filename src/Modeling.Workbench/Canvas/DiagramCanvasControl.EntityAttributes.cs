using Avalonia;
using Avalonia.Media;
using Modeling.Domain.Diagrams;
using Modeling.Workbench.Themes;

namespace Modeling.Workbench.Canvas;

public sealed partial class DiagramCanvasControl
{
    private const double EntityRowHeight = 21;

    /// <summary>在实体卡片中按列绘制属性，窄图元优先保留标记并在各文本列单独截断。</summary>
    /// <param name="context">绘制画布或打印页的上下文。</param>
    /// <param name="card">实体卡片的实际边界。</param>
    /// <param name="rows">按模型属性顺序提供的结构化行。</param>
    /// <param name="preferences">当前图纸控制名称、代码、键、类型和必填的可见性。</param>
    /// <param name="palette">当前主题的文字和交替行颜色。</param>
    private static void DrawEntityAttributeRows(DrawingContext context, Rect card, IReadOnlyList<CanvasEntityAttributeRow> rows,
        DiagramDisplayPreferences preferences, WorkbenchThemePalette palette)
    {
        if (rows.Count == 0) return;
        const double fontSize = 12;
        const double rowHeight = EntityRowHeight;
        const double gutter = 8;
        var textBrush = new SolidColorBrush(palette.TableTextColor);
        var alternateBrush = new SolidColorBrush(palette.TableRowAltColor);
        var columns = new List<(Func<CanvasEntityAttributeRow, string> Text, double Width, bool Marker)>();

        /// <summary>测量所有行的同一文本列，使每一行使用相同的起点。</summary>
        /// <param name="text">从属性行取出当前列的文字。</param>
        void AddTextColumn(Func<CanvasEntityAttributeRow, string> text)
        {
            double width = rows.Max(row => CreateText(text(row), fontSize, FontWeight.Normal, textBrush, card.Width).Width);
            columns.Add((text, Math.Max(28, width + gutter), false));
        }

        if (preferences.ShowAttributeNames) AddTextColumn(row => row.Name);
        if (preferences.ShowAttributeCodes) AddTextColumn(row => row.Code);
        if (preferences.ShowKeys) columns.Add((row => row.IsPrimaryIdentifier ? "PI" : "", 26, true));
        if (preferences.ShowDataTypes) AddTextColumn(row => row.DataType);
        if (preferences.ShowNullability) columns.Add((row => row.IsMandatory ? "M" : "", 23, true));
        if (columns.Count == 0) return;

        // 保存原图符宽度。过长的名称、代码和类型共享可用宽度，短标记不会被挤到卡片外。
        double desiredTextWidth = columns.Where(column => !column.Marker).Sum(column => column.Width);
        double markerWidth = columns.Where(column => column.Marker).Sum(column => column.Width);
        double scale = desiredTextWidth == 0 ? 1 : Math.Clamp((card.Width - 18 - markerWidth) / desiredTextWidth, 0, 1);
        var widths = columns.Select(column => column.Marker ? column.Width : column.Width * scale).ToArray();
        double rowY = card.Y + HeaderHeight + 4;
        for (int index = 0; index < rows.Count && rowY + rowHeight <= card.Bottom; index++, rowY += rowHeight)
        {
            if (index % 2 == 1)
                context.FillRectangle(alternateBrush, new Rect(card.X + 1.5, rowY, card.Width - 3, rowHeight));

            double x = card.X + 9;
            for (int columnIndex = 0; columnIndex < columns.Count; columnIndex++)
            {
                var column = columns[columnIndex];
                double width = widths[columnIndex];
                string value = column.Text(rows[index]);
                if (value.Length > 0 && width > gutter)
                {
                    using var clip = context.PushClip(new Rect(x, rowY, width - gutter / 2, rowHeight));
                    var text = CreateText(value, column.Marker ? 10.5 : fontSize,
                        column.Marker ? FontWeight.Bold : FontWeight.Normal, textBrush, width - gutter);
                    context.DrawText(text, new Point(x, rowY + (rowHeight - text.Height) / 2));
                }
                x += width;
            }
        }
    }
}
