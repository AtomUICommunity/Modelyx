using System.Text;
using Modeling.Domain.Documents;
using Modeling.Domain.ObjectOriented;

namespace Modeling.Application.CodeGen;

/// <summary>
/// 面向对象模型（OOM）多语言源码生成器，支持根据 UML 类图实时生成 C#、Java 与 TypeScript 代码（含继承、接口实现、属性与方法签名）。
/// </summary>
public sealed class OomCodeGenerator : IOomCodeGenerator
{
    private static bool IsCodeType(OomClassifier classifier) =>
        classifier.Kind is OomClassifierKind.Class or OomClassifierKind.Interface or OomClassifierKind.AbstractClass or OomClassifierKind.Enum;

    /// <summary>
    /// 初始化 OOM 代码生成器实例。
    /// </summary>
    public OomCodeGenerator()
    {
    }

    /// <summary>
    /// 为文档中的全部 UML 分类器生成目标语言代码。
    /// </summary>
    /// <param name="document">源模型文档。</param>
    /// <param name="language">目标编程语言。</param>
    /// <returns>可直接预览、复制或导出的源代码。</returns>
    public string Generate(ModelDocument document, TargetCodeLanguage language)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (!document.OomClassifiers.Any(IsCodeType))
        {
            return "// 当前文档尚无 OOM 面向对象模型分类器，可在 UML 类图中新建类/接口或点击“PDM → OOM 转换”。";
        }

        return language switch
        {
            TargetCodeLanguage.Java => GenerateJava(document),
            TargetCodeLanguage.TypeScript => GenerateTypeScript(document),
            _ => GenerateCSharp(document)
        };
    }

    /// <summary>
    /// 生成 C# 源码。
    /// </summary>
    /// <param name="document">源文档。</param>
    /// <returns>C# 代码文本。</returns>
    private static string GenerateCSharp(ModelDocument document)
    {
        StringBuilder sb = new();
        sb.AppendLine("// ============================================================");
        sb.AppendLine($"// Modelyx OOM 代码生成 (C#) - 模型: {document.DisplayName}");
        sb.AppendLine("// ============================================================");
        sb.AppendLine();

        foreach (IGrouping<string, OomClassifier> nsGroup in document.OomClassifiers.Where(IsCodeType)
            .OrderBy(c => c.Namespace, StringComparer.Ordinal)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .GroupBy(c => string.IsNullOrWhiteSpace(c.Namespace) ? "Enterprise.Domain" : c.Namespace))
        {
            sb.AppendLine($"namespace {nsGroup.Key};");
            sb.AppendLine();

            foreach (OomClassifier cls in nsGroup)
            {
                if (!string.IsNullOrWhiteSpace(cls.Comment))
                {
                    sb.AppendLine("/// <summary>");
                    sb.AppendLine($"/// {cls.Comment}");
                    sb.AppendLine("/// </summary>");
                }

                string declarationKind = cls.Kind switch
                {
                    OomClassifierKind.Interface => "public interface",
                    OomClassifierKind.AbstractClass => "public abstract class",
                    OomClassifierKind.Enum => "public enum",
                    _ => "public class"
                };

                List<string> baseTypes = ResolveBaseTypeNames(document, cls.Id);
                string inheritanceClause = baseTypes.Count > 0 && cls.Kind != OomClassifierKind.Enum
                    ? $" : {string.Join(", ", baseTypes)}"
                    : string.Empty;

                sb.AppendLine($"{declarationKind} {cls.Name}{inheritanceClause}");
                sb.AppendLine("{");

                if (cls.Kind == OomClassifierKind.Enum)
                {
                    for (int i = 0; i < cls.Attributes.Count; i++)
                    {
                        OomAttribute item = cls.Attributes[i];
                        string comma = i < cls.Attributes.Count - 1 ? "," : string.Empty;
                        sb.AppendLine($"    {item.Name}{comma}");
                    }
                }
                else
                {
                    foreach (OomAttribute attr in cls.Attributes)
                    {
                        string vis = cls.Kind == OomClassifierKind.Interface ? string.Empty : $"{FormatCSharpVisibility(attr.Visibility)} ";
                        string staticMod = attr.IsStatic ? "static " : string.Empty;
                        string defaultInit = string.IsNullOrWhiteSpace(attr.DefaultValue) ? string.Empty : $" = {attr.DefaultValue};";
                        sb.AppendLine($"    {vis}{staticMod}{attr.DataType} {attr.Name} {{ get; set; }}{defaultInit}");
                    }

                    if (cls.Attributes.Count > 0 && cls.Operations.Count > 0)
                    {
                        sb.AppendLine();
                    }

                    foreach (OomOperation op in cls.Operations)
                    {
                        if (cls.Kind == OomClassifierKind.Interface)
                        {
                            sb.AppendLine($"    {op.ReturnType} {op.Name}({op.ParametersSignature});");
                        }
                        else
                        {
                            string vis = FormatCSharpVisibility(op.Visibility);
                            string mods = op.IsAbstract ? "abstract " : op.IsStatic ? "static " : string.Empty;
                            if (op.IsAbstract)
                            {
                                sb.AppendLine($"    {vis} {mods}{op.ReturnType} {op.Name}({op.ParametersSignature});");
                            }
                            else
                            {
                                sb.AppendLine($"    {vis} {mods}{op.ReturnType} {op.Name}({op.ParametersSignature})");
                                sb.AppendLine("    {");
                                sb.AppendLine("        throw new NotImplementedException();");
                                sb.AppendLine("    }");
                            }
                        }
                    }
                }

                sb.AppendLine("}");
                sb.AppendLine();
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// 生成 Java 源码。
    /// </summary>
    /// <param name="document">源文档。</param>
    /// <returns>Java 代码文本。</returns>
    private static string GenerateJava(ModelDocument document)
    {
        StringBuilder sb = new();
        sb.AppendLine("// ============================================================");
        sb.AppendLine($"// Modelyx OOM 代码生成 (Java) - 模型: {document.DisplayName}");
        sb.AppendLine("// ============================================================");
        sb.AppendLine();

        foreach (OomClassifier cls in document.OomClassifiers.Where(IsCodeType).OrderBy(c => c.Name, StringComparer.Ordinal))
        {
            string kindKw = cls.Kind switch
            {
                OomClassifierKind.Interface => "public interface",
                OomClassifierKind.AbstractClass => "public abstract class",
                OomClassifierKind.Enum => "public enum",
                _ => "public class"
            };

            string? extendsName = document.OomRelationships
                .Where(r => string.Equals(r.SourceClassifierId, cls.Id, StringComparison.Ordinal) && r.Kind == OomRelationKind.Inheritance)
                .Select(r => document.FindOomClassifier(r.TargetClassifierId)?.Name)
                .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));

            List<string> implNames = document.OomRelationships
                .Where(r => string.Equals(r.SourceClassifierId, cls.Id, StringComparison.Ordinal) && r.Kind == OomRelationKind.Realization)
                .Select(r => document.FindOomClassifier(r.TargetClassifierId)?.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Cast<string>()
                .ToList();

            string clause = string.Empty;
            if (!string.IsNullOrWhiteSpace(extendsName) && cls.Kind != OomClassifierKind.Enum)
            {
                clause += $" extends {extendsName}";
            }

            if (implNames.Count > 0 && cls.Kind != OomClassifierKind.Enum)
            {
                clause += $" implements {string.Join(", ", implNames)}";
            }

            sb.AppendLine($"{kindKw} {cls.Name}{clause} {{");
            if (cls.Kind == OomClassifierKind.Enum)
            {
                sb.AppendLine($"    {string.Join(", ", cls.Attributes.Select(a => a.Name.ToUpperInvariant()))};");
            }
            else
            {
                foreach (OomAttribute attr in cls.Attributes)
                {
                    string javaType = MapToJavaType(attr.DataType);
                    string vis = cls.Kind == OomClassifierKind.Interface ? string.Empty : $"{FormatJavaVisibility(attr.Visibility)} ";
                    sb.AppendLine($"    {vis}{javaType} {ToCamelCase(attr.Name)};");
                }

                foreach (OomOperation op in cls.Operations)
                {
                    string ret = MapToJavaType(op.ReturnType);
                    if (cls.Kind == OomClassifierKind.Interface || op.IsAbstract)
                    {
                        string prefix = cls.Kind == OomClassifierKind.Interface ? string.Empty : $"{FormatJavaVisibility(op.Visibility)} abstract ";
                        sb.AppendLine($"    {prefix}{ret} {ToCamelCase(op.Name)}({op.ParametersSignature});");
                    }
                    else
                    {
                        sb.AppendLine($"    {FormatJavaVisibility(op.Visibility)} {ret} {ToCamelCase(op.Name)}({op.ParametersSignature}) {{");
                        sb.AppendLine("        throw new UnsupportedOperationException();");
                        sb.AppendLine("    }");
                    }
                }
            }

            sb.AppendLine("}");
            sb.AppendLine();
        }

        return sb.ToString();
    }

    /// <summary>
    /// 生成 TypeScript 源码。
    /// </summary>
    /// <param name="document">源文档。</param>
    /// <returns>TypeScript 代码文本。</returns>
    private static string GenerateTypeScript(ModelDocument document)
    {
        StringBuilder sb = new();
        sb.AppendLine("// ============================================================");
        sb.AppendLine($"// Modelyx OOM 代码生成 (TypeScript) - 模型: {document.DisplayName}");
        sb.AppendLine("// ============================================================");
        sb.AppendLine();

        foreach (OomClassifier cls in document.OomClassifiers.Where(IsCodeType).OrderBy(c => c.Name, StringComparer.Ordinal))
        {
            string kindKw = cls.Kind switch
            {
                OomClassifierKind.Interface => "export interface",
                OomClassifierKind.AbstractClass => "export abstract class",
                OomClassifierKind.Enum => "export enum",
                _ => "export class"
            };

            List<string> baseTypes = ResolveBaseTypeNames(document, cls.Id);
            string clause = baseTypes.Count > 0 && cls.Kind != OomClassifierKind.Enum
                ? (cls.Kind == OomClassifierKind.Interface ? $" extends {string.Join(", ", baseTypes)}" : $" implements {string.Join(", ", baseTypes)}")
                : string.Empty;

            sb.AppendLine($"{kindKw} {cls.Name}{clause} {{");
            if (cls.Kind == OomClassifierKind.Enum)
            {
                foreach (OomAttribute attr in cls.Attributes)
                {
                    sb.AppendLine($"  {attr.Name} = '{attr.Name}',");
                }
            }
            else
            {
                foreach (OomAttribute attr in cls.Attributes)
                {
                    bool nullable = attr.DataType.EndsWith('?');
                    string tsType = MapToTypeScriptType(attr.DataType);
                    string opt = nullable ? "?" : string.Empty;
                    sb.AppendLine($"  {ToCamelCase(attr.Name)}{opt}: {tsType};");
                }

                foreach (OomOperation op in cls.Operations)
                {
                    string tsRet = MapToTypeScriptType(op.ReturnType);
                    sb.AppendLine($"  {ToCamelCase(op.Name)}({op.ParametersSignature}): {tsRet};");
                }
            }

            sb.AppendLine("}");
            sb.AppendLine();
        }

        return sb.ToString();
    }

    /// <summary>
    /// 解析指定分类器继承的父类和实现的接口名称列表。
    /// </summary>
    /// <param name="document">源文档。</param>
    /// <param name="classifierId">分类器稳定标识。</param>
    /// <returns>基类与接口名称集合。</returns>
    private static List<string> ResolveBaseTypeNames(ModelDocument document, string classifierId)
    {
        return document.OomRelationships
            .Where(r => string.Equals(r.SourceClassifierId, classifierId, StringComparison.Ordinal)
                && r.Kind is OomRelationKind.Inheritance or OomRelationKind.Realization)
            .OrderBy(r => r.Kind)
            .Select(r => document.FindOomClassifier(r.TargetClassifierId)?.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Cast<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 格式化 C# 可见性关键字。
    /// </summary>
    /// <param name="visibility">可见性枚举。</param>
    /// <returns>关键字文本。</returns>
    private static string FormatCSharpVisibility(OomVisibility visibility)
    {
        return visibility switch
        {
            OomVisibility.Protected => "protected",
            OomVisibility.Internal => "internal",
            OomVisibility.Private => "private",
            _ => "public"
        };
    }

    /// <summary>
    /// 格式化 Java 可见性关键字。
    /// </summary>
    /// <param name="visibility">可见性枚举。</param>
    /// <returns>关键字文本。</returns>
    private static string FormatJavaVisibility(OomVisibility visibility)
    {
        return visibility switch
        {
            OomVisibility.Protected => "protected",
            OomVisibility.Private => "private",
            OomVisibility.Internal => "protected",
            _ => "public"
        };
    }

    /// <summary>
    /// 将通用类型名映射为 Java 类型名。
    /// </summary>
    /// <param name="typeName">通用类型名。</param>
    /// <returns>Java 类型名。</returns>
    private static string MapToJavaType(string typeName)
    {
        string core = typeName.Trim().TrimEnd('?');
        return core.ToLowerInvariant() switch
        {
            "int" => "Integer",
            "long" => "Long",
            "short" => "Short",
            "decimal" => "java.math.BigDecimal",
            "double" => "Double",
            "bool" => "Boolean",
            "string" => "String",
            "datetime" or "datetimeoffset" => "java.time.LocalDateTime",
            "dateonly" => "java.time.LocalDate",
            "guid" => "java.util.UUID",
            "byte[]" => "byte[]",
            "void" => "void",
            _ => core
        };
    }

    /// <summary>
    /// 将通用类型名映射为 TypeScript 类型名。
    /// </summary>
    /// <param name="typeName">通用类型名。</param>
    /// <returns>TypeScript 类型名。</returns>
    private static string MapToTypeScriptType(string typeName)
    {
        string core = typeName.Trim().TrimEnd('?');
        return core.ToLowerInvariant() switch
        {
            "int" or "long" or "short" or "decimal" or "double" => "number",
            "bool" => "boolean",
            "string" or "guid" => "string",
            "datetime" or "datetimeoffset" or "dateonly" => "string",
            "byte[]" => "Uint8Array",
            "void" => "void",
            _ => core
        };
    }

    /// <summary>
    /// 将 PascalCase 成员名转换为 camelCase。
    /// </summary>
    /// <param name="name">原始标识符。</param>
    /// <returns>小驼峰名称。</returns>
    private static string ToCamelCase(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
