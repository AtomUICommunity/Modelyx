using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;

namespace Modeling.Workbench.Converters;

/// <summary>
/// 将面板可见性布尔值转换为 <see cref="GridLength"/>（可见时返回指定默认像素尺寸，隐藏时返回 0），
/// 配合 <see cref="GridSplitter"/> 拖拽伸缩时彻底消除固定尺寸 <c>Border</c> 导致的留白问题。
/// </summary>
public sealed class BoolToGridLengthConverter : IValueConverter
{
    /// <summary>获取全局共享转换器单例。</summary>
    public static BoolToGridLengthConverter Instance { get; } = new();

    /// <summary>将布尔可见状态转换为像素网格长度。</summary>
    /// <param name="value">布尔值（面板是否可见）。</param>
    /// <param name="targetType">目标类型。</param>
    /// <param name="parameter">可见时的默认像素尺寸字符串（如 <c>236</c>、<c>252</c>、<c>360</c>）。</param>
    /// <param name="culture">区域文化信息。</param>
    /// <returns>对应的 <see cref="GridLength"/> 实例。</returns>
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool visible = value is true;
        if (!visible)
        {
            return new GridLength(0, GridUnitType.Pixel);
        }

        if (parameter is string raw && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double pixels) && pixels > 0)
        {
            return new GridLength(pixels, GridUnitType.Pixel);
        }

        return new GridLength(240, GridUnitType.Pixel);
    }

    /// <summary>不支持反向转换。</summary>
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Avalonia.Data.BindingOperations.DoNothing;
}
