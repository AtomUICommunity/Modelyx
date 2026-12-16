namespace Modeling.Domain.Diagrams;

/// <summary>数据模型图纸中关系和外键两端的显示记法，独立于关系定义及折线路径。</summary>
public enum RelationshipNotation
{
    /// <summary>以空心圆、短杠和三叉表示零、一与多。</summary>
    CrowFoot = 0,

    /// <summary>沿用工作台的方向箭头和关系标签。</summary>
    Arrow = 1
}
