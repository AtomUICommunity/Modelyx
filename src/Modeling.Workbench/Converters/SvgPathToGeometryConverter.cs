using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Modeling.Workbench.Converters;

/// <summary>
/// 将 SVG 路径字符串延迟解析为 Avalonia <see cref="Geometry"/> 的值转换器，确保 ViewModel 保持纯数据化且可无头单元测试。
/// </summary>
public sealed class SvgPathToGeometryConverter : IValueConverter
{
    /// <summary>
    /// 获取可复用的静态单例转换器实例。
    /// </summary>
    public static SvgPathToGeometryConverter Instance { get; } = new();

    /// <summary>
    /// 初始化 SVG 路径几何转换器实例。
    /// </summary>
    public SvgPathToGeometryConverter()
    {
    }

    /// <summary>
    /// 将 SVG 路径文本转换为 <see cref="Geometry"/> 对象。
    /// </summary>
    /// <param name="value">SVG 路径字符串。</param>
    /// <param name="targetType">目标绑定类型。</param>
    /// <param name="parameter">可选转换参数。</param>
    /// <param name="culture">区域性信息。</param>
    /// <returns>解析成功返回矢量几何，否则返回 <c>null</c>。</returns>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string pathData && !string.IsNullOrWhiteSpace(pathData))
        {
            try
            {
                return Geometry.Parse(pathData);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// 反向转换（单向绑定不需要支持）。
    /// </summary>
    /// <param name="value">目标值。</param>
    /// <param name="targetType">源类型。</param>
    /// <param name="parameter">可选参数。</param>
    /// <param name="culture">区域性信息。</param>
    /// <returns>不支持标志。</returns>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return Avalonia.Data.BindingOperations.DoNothing;
    }
}
