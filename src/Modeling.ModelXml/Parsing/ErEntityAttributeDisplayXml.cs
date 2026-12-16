using System.Xml.Linq;
using Modeling.Domain.Diagrams;

namespace Modeling.ModelXml.Parsing;

/// <summary>保存 Modelyx 的实体属性列偏好，保留原文件的 显示选项和其他扩展。</summary>
internal static class ErEntityAttributeDisplayXml
{
    private const string Target = "Modelyx-EntityAttributeDisplay";

    /// <summary>读取当前 CDM 或 LDM 图纸的实体属性列设置。缺省或未识别的列维持默认可见。</summary>
    /// <param name="element">正在导入的实体图纸元素。</param>
    /// <param name="preferences">已初始化的图纸偏好对象。</param>
    internal static void Read(XElement element, DiagramDisplayPreferences preferences)
    {
        var hidden = element.Nodes().OfType<XProcessingInstruction>().FirstOrDefault(p => p.Target == Target)?.Data
            .Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        preferences.ShowAttributeNames = !hidden.Contains("name");
        preferences.ShowAttributeCodes = !hidden.Contains("code");
        preferences.ShowDataTypes = !hidden.Contains("type");
        preferences.ShowKeys = !hidden.Contains("key");
        preferences.ShowNullability = !hidden.Contains("mandatory");
    }

    /// <summary>写入当前隐藏的列，默认全部可见的图纸无需添加 Modelyx 扩展。</summary>
    /// <param name="element">正在生成的原生实体图纸元素。</param>
    /// <param name="preferences">图纸保存时的实体属性列设置。</param>
    internal static void Write(XElement element, DiagramDisplayPreferences preferences)
    {
        List<string> hidden = [];
        if (!preferences.ShowAttributeNames) hidden.Add("name");
        if (!preferences.ShowAttributeCodes) hidden.Add("code");
        if (!preferences.ShowDataTypes) hidden.Add("type");
        if (!preferences.ShowKeys) hidden.Add("key");
        if (!preferences.ShowNullability) hidden.Add("mandatory");
        if (hidden.Count > 0) element.Add(new XProcessingInstruction(Target, string.Join(' ', hidden)));
    }
}
