namespace Modeling.Domain.ObjectOriented;

/// <summary>
/// 表示 UML 类成员（属性或操作方法）的访问可见性修饰符。
/// </summary>
public enum OomVisibility
{
    /// <summary>
    /// 公开成员（UML 记号 <c>+</c>）。
    /// </summary>
    Public = 0,

    /// <summary>
    /// 受保护成员（UML 记号 <c>#</c>）。
    /// </summary>
    Protected = 1,

    /// <summary>
    /// 程序集/包内部可见成员（UML 记号 <c>~</c>）。
    /// </summary>
    Internal = 2,

    /// <summary>
    /// 私有成员（UML 记号 <c>-</c>）。
    /// </summary>
    Private = 3
}
