using System.Text.RegularExpressions;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.ObjectOriented;
using Modeling.Domain.Shared;

namespace Modeling.Application.CodeGen;

/// <summary>
/// 跨平台面向对象源代码逆向工程解析器，支持从 C#、Java 与 TypeScript 源码提取类/接口/抽象类/枚举、属性、方法、继承/实现/关联关系并自动生成 UML 类图。
/// </summary>
public sealed partial class OomCodeReverseEngineer : IOomCodeReverseEngineer
{
    /// <summary>
    /// 初始化源码逆向工程解析器实例。
    /// </summary>
    public OomCodeReverseEngineer()
    {
    }

    /// <summary>
    /// 从指定语言的源代码文本逆向构建 OOM 模型文档及 UML 类图。
    /// </summary>
    /// <param name="sourceCode">源代码文本。</param>
    /// <param name="language">源语言类型（C# / Java / TypeScript）。</param>
    /// <param name="modelName">文档显示名称。</param>
    /// <returns>完整 OOM 模型文档。</returns>
    public ModelDocument ReverseEngineer(string sourceCode, TargetCodeLanguage language, string modelName = "逆向面向对象模型")
    {
        ArgumentNullException.ThrowIfNull(sourceCode);

        string cleaned = StripComments(sourceCode);
        string currentNamespace = ExtractNamespace(cleaned, language);
        ModelDocument doc = new()
        {
            DisplayName = string.IsNullOrWhiteSpace(modelName) ? "逆向面向对象模型" : modelName.Trim(),
            Kind = ModelKind.ObjectOriented
        };

        List<(OomClassifier Classifier, List<string> BaseNames, List<string> InterfaceNames)> pending = [];
        MatchCollection typeMatches = TypeHeaderRegex().Matches(cleaned);
        foreach (Match match in typeMatches)
        {
            string modifiers = match.Groups["mods"].Value;
            string keyword = match.Groups["kind"].Value;
            string typeName = match.Groups["name"].Value;
            string inheritanceClause = match.Groups["inherit"].Value;

            int braceStart = cleaned.IndexOf('{', match.Index + match.Length - 1);
            if (braceStart < 0) continue;
            string body = ExtractBalancedBody(cleaned, braceStart);

            OomClassifierKind kind = keyword switch
            {
                "interface" => OomClassifierKind.Interface,
                "enum" => OomClassifierKind.Enum,
                _ when modifiers.Contains("abstract", StringComparison.Ordinal) => OomClassifierKind.AbstractClass,
                _ => OomClassifierKind.Class
            };

            OomClassifier classifier = new()
            {
                Name = typeName,
                DisplayName = typeName,
                Kind = kind,
                Namespace = currentNamespace
            };

            if (kind == OomClassifierKind.Enum)
            {
                ParseEnumLiterals(body, classifier);
            }
            else if (language == TargetCodeLanguage.TypeScript)
            {
                ParseTypeScriptMembers(body, classifier);
            }
            else
            {
                ParseCSharpOrJavaMembers(body, classifier, language);
            }

            (List<string> bases, List<string> interfaces) = ParseInheritanceClause(inheritanceClause, language, kind);
            doc.OomClassifiers.Add(classifier);
            pending.Add((classifier, bases, interfaces));
        }

        // 建立分类器名称查找表，解析继承、接口实现与属性引用关联
        Dictionary<string, OomClassifier> byName = doc.OomClassifiers
            .GroupBy(c => c.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        HashSet<string> seenRelations = new(StringComparer.Ordinal);
        foreach ((OomClassifier cls, List<string> bases, List<string> interfaces) in pending)
        {
            foreach (string baseName in bases)
            {
                if (!byName.TryGetValue(baseName, out OomClassifier? target) || target.Id == cls.Id) continue;
                OomRelationKind relKind = target.Kind == OomClassifierKind.Interface && cls.Kind != OomClassifierKind.Interface
                    ? OomRelationKind.Realization
                    : OomRelationKind.Inheritance;
                AddUniqueRelation(doc, seenRelations, cls.Id, target.Id, relKind, relKind == OomRelationKind.Realization ? "implements" : "extends");
            }

            foreach (string ifaceName in interfaces)
            {
                if (!byName.TryGetValue(ifaceName, out OomClassifier? target) || target.Id == cls.Id) continue;
                AddUniqueRelation(doc, seenRelations, cls.Id, target.Id, OomRelationKind.Realization, "implements");
            }

            foreach (OomAttribute attr in cls.Attributes)
            {
                string bareType = UnwrapCollectionType(attr.DataType);
                if (byName.TryGetValue(bareType, out OomClassifier? target) && target.Id != cls.Id)
                {
                    bool isCollection = !string.Equals(bareType, attr.DataType.Trim('?'), StringComparison.Ordinal);
                    AddUniqueRelation(doc, seenRelations, cls.Id, target.Id, OomRelationKind.Association, attr.Name, "1", isCollection ? "0..*" : "1");
                }
            }
        }

        // 自动布局 UML 类图
        Diagram diagram = new()
        {
            Name = $"{doc.DisplayName} - 类图",
            Kind = DiagramKind.UmlClass
        };
        Dictionary<string, string> symbolByClassifier = new(StringComparer.Ordinal);
        for (int i = 0; i < doc.OomClassifiers.Count; i++)
        {
            OomClassifier cls = doc.OomClassifiers[i];
            int rowCount = Math.Max(3, cls.Attributes.Count + cls.Operations.Count);
            DiagramNodeSymbol sym = new()
            {
                ModelObjectId = cls.Id,
                Kind = DiagramSymbolKind.UmlClassifier,
                X = 60 + (i % 3) * 320,
                Y = 60 + (i / 3) * 240,
                Width = 250,
                Height = Math.Clamp(92 + rowCount * 18, 120, 260)
            };
            diagram.NodeSymbols.Add(sym);
            symbolByClassifier[cls.Id] = sym.Id;
        }

        foreach (OomRelationship rel in doc.OomRelationships)
        {
            if (symbolByClassifier.TryGetValue(rel.SourceClassifierId, out string? srcId)
                && symbolByClassifier.TryGetValue(rel.TargetClassifierId, out string? dstId))
            {
                diagram.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    ModelRelationId = rel.Id,
                    SourceNodeSymbolId = srcId,
                    TargetNodeSymbolId = dstId,
                    StyleKind = "Uml" + rel.Kind,
                    Label = rel.Name,
                    SourceCardinality = rel.SourceMultiplicity,
                    TargetCardinality = rel.TargetMultiplicity
                });
            }
        }

        doc.Diagrams.Add(diagram);
        doc.DefaultDiagramId = diagram.Id;
        return doc;
    }

    /// <summary>向模型追加去重后的 UML 分类器关系。</summary>
    private static void AddUniqueRelation(
        ModelDocument doc,
        HashSet<string> seen,
        string sourceId,
        string targetId,
        OomRelationKind kind,
        string label,
        string sourceCard = "",
        string targetCard = "")
    {
        string key = $"{sourceId}|{targetId}|{kind}|{label}";
        if (!seen.Add(key)) return;
        doc.OomRelationships.Add(new OomRelationship
        {
            Name = label,
            Kind = kind,
            SourceClassifierId = sourceId,
            TargetClassifierId = targetId,
            SourceMultiplicity = sourceCard,
            TargetMultiplicity = targetCard
        });
    }

    /// <summary>移除单行与多行注释，保留原始行结构。</summary>
    private static string StripComments(string source)
    {
        string noBlock = BlockCommentRegex().Replace(source, string.Empty);
        return LineCommentRegex().Replace(noBlock, string.Empty);
    }

    /// <summary>提取 C# <c>namespace</c> 或 Java <c>package</c> 声明。</summary>
    private static string ExtractNamespace(string source, TargetCodeLanguage language)
    {
        if (language == TargetCodeLanguage.TypeScript) return "TypeScript.Module";
        Match m = NamespaceRegex().Match(source);
        return m.Success ? m.Groups[1].Value.Trim() : "Domain";
    }

    /// <summary>提取从开大括号开始的平衡类型声明体。</summary>
    private static string ExtractBalancedBody(string text, int openBraceIndex)
    {
        int depth = 0;
        for (int i = openBraceIndex; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return text[(openBraceIndex + 1)..i];
                }
            }
        }
        return text[(openBraceIndex + 1)..];
    }

    /// <summary>解析枚举类型的所有枚举项成员。</summary>
    private static void ParseEnumLiterals(string body, OomClassifier classifier)
    {
        foreach (string raw in body.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed = raw.Trim();
            int eq = trimmed.IndexOf('=');
            string name = (eq >= 0 ? trimmed[..eq] : trimmed).Trim();
            if (IdentifierRegex().IsMatch(name))
            {
                classifier.Attributes.Add(new OomAttribute
                {
                    Name = name,
                    DataType = classifier.Name,
                    Visibility = OomVisibility.Public,
                    DefaultValue = eq >= 0 ? trimmed[(eq + 1)..].Trim() : null
                });
            }
        }
    }

    /// <summary>解析 C# 与 Java 类型体内的属性、字段与方法声明。</summary>
    private static void ParseCSharpOrJavaMembers(string body, OomClassifier classifier, TargetCodeLanguage language)
    {
        string topLevel = StripNestedBlocks(body);

        // 先匹配方法声明
        HashSet<string> seenOps = new(StringComparer.Ordinal);
        foreach (Match m in CSharpJavaMethodRegex().Matches(topLevel))
        {
            string name = m.Groups["name"].Value;
            if (name == classifier.Name || name is "if" or "for" or "foreach" or "while" or "switch" or "catch" or "return" or "new")
                continue;
            string mods = m.Groups["mods"].Value;
            string retType = m.Groups["ret"].Value.Trim();
            string parameters = m.Groups["params"].Value.Trim();
            if (seenOps.Add($"{name}({parameters})"))
            {
                classifier.Operations.Add(new OomOperation
                {
                    Name = name,
                    ReturnType = retType,
                    ParametersSignature = parameters,
                    Visibility = ParseVisibility(mods, classifier.Kind == OomClassifierKind.Interface),
                    IsStatic = mods.Contains("static", StringComparison.Ordinal),
                    IsAbstract = mods.Contains("abstract", StringComparison.Ordinal) || classifier.Kind == OomClassifierKind.Interface
                });
            }
        }

        // 再匹配属性与字段声明
        HashSet<string> seenAttrs = new(StringComparer.Ordinal);
        foreach (Match m in CSharpJavaFieldOrPropRegex().Matches(topLevel))
        {
            string name = m.Groups["name"].Value;
            string mods = m.Groups["mods"].Value;
            string type = m.Groups["type"].Value.Trim();
            if (name is "get" or "set" or "init" or "return" or "throw" || type is "return" or "new" or "class" or "interface")
                continue;
            if (seenAttrs.Add(name))
            {
                classifier.Attributes.Add(new OomAttribute
                {
                    Name = name,
                    DataType = type,
                    Visibility = ParseVisibility(mods, classifier.Kind == OomClassifierKind.Interface || language == TargetCodeLanguage.CSharp && mods.Contains("public", StringComparison.Ordinal)),
                    IsStatic = mods.Contains("static", StringComparison.Ordinal)
                });
            }
        }
    }

    /// <summary>解析 TypeScript 类或接口体内的属性与方法声明。</summary>
    private static void ParseTypeScriptMembers(string body, OomClassifier classifier)
    {
        string topLevel = StripNestedBlocks(body);
        foreach (Match m in TypeScriptMethodRegex().Matches(topLevel))
        {
            string name = m.Groups["name"].Value;
            if (name is "constructor" or "if" or "for" or "while" or "switch") continue;
            string mods = m.Groups["mods"].Value;
            string ret = string.IsNullOrWhiteSpace(m.Groups["ret"].Value) ? "void" : m.Groups["ret"].Value.Trim();
            classifier.Operations.Add(new OomOperation
            {
                Name = name,
                ReturnType = ret,
                ParametersSignature = m.Groups["params"].Value.Trim(),
                Visibility = ParseVisibility(mods, true),
                IsStatic = mods.Contains("static", StringComparison.Ordinal),
                IsAbstract = mods.Contains("abstract", StringComparison.Ordinal) || classifier.Kind == OomClassifierKind.Interface
            });
        }

        foreach (Match m in TypeScriptFieldRegex().Matches(topLevel))
        {
            string name = m.Groups["name"].Value;
            string mods = m.Groups["mods"].Value;
            string type = m.Groups["type"].Value.Trim();
            if (classifier.Attributes.All(a => a.Name != name))
            {
                classifier.Attributes.Add(new OomAttribute
                {
                    Name = name,
                    DataType = type,
                    Visibility = ParseVisibility(mods, true),
                    IsStatic = mods.Contains("static", StringComparison.Ordinal)
                });
            }
        }
    }

    /// <summary>折叠成员方法体内的花括号内容，避免将局部变量误识别为类成员。</summary>
    private static string StripNestedBlocks(string body)
    {
        System.Text.StringBuilder sb = new(body.Length);
        int depth = 0;
        for (int i = 0; i < body.Length; i++)
        {
            char ch = body[i];
            if (ch == '{')
            {
                if (depth == 0) sb.Append("{ }");
                depth++;
            }
            else if (ch == '}')
            {
                if (depth > 0) depth--;
            }
            else if (depth == 0)
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
    }

    /// <summary>解析继承与接口实现列表。</summary>
    private static (List<string> Bases, List<string> Interfaces) ParseInheritanceClause(string clause, TargetCodeLanguage language, OomClassifierKind kind)
    {
        List<string> bases = [];
        List<string> interfaces = [];
        if (string.IsNullOrWhiteSpace(clause)) return (bases, interfaces);

        if (language == TargetCodeLanguage.CSharp)
        {
            string list = clause.Trim().TrimStart(':').Trim();
            foreach (string raw in SplitTopLevel(list))
            {
                string clean = StripGenericArgs(raw);
                if (string.IsNullOrEmpty(clean)) continue;
                if (kind == OomClassifierKind.Interface || (clean.StartsWith('I') && clean.Length > 1 && char.IsUpper(clean[1])))
                    interfaces.Add(clean);
                else
                    bases.Add(clean);
            }
        }
        else
        {
            Match ext = ExtendsRegex().Match(clause);
            if (ext.Success)
            {
                foreach (string raw in SplitTopLevel(ext.Groups[1].Value))
                {
                    string clean = StripGenericArgs(raw);
                    if (!string.IsNullOrEmpty(clean)) bases.Add(clean);
                }
            }

            Match impl = ImplementsRegex().Match(clause);
            if (impl.Success)
            {
                foreach (string raw in SplitTopLevel(impl.Groups[1].Value))
                {
                    string clean = StripGenericArgs(raw);
                    if (!string.IsNullOrEmpty(clean)) interfaces.Add(clean);
                }
            }
        }

        return (bases, interfaces);
    }

    /// <summary>按顶层逗号拆分继承列表，不切分泛型尖括号内部。</summary>
    private static IEnumerable<string> SplitTopLevel(string input)
    {
        int depth = 0, start = 0;
        for (int i = 0; i <= input.Length; i++)
        {
            char ch = i == input.Length ? ',' : input[i];
            if (ch == '<') depth++;
            else if (ch == '>') depth--;
            else if (ch == ',' && depth == 0)
            {
                yield return input[start..i].Trim();
                start = i + 1;
            }
        }
    }

    /// <summary>移除泛型参数及命名空间限定符，提取核心类型短名。</summary>
    private static string StripGenericArgs(string typeText)
    {
        string trimmed = typeText.Trim();
        int lt = trimmed.IndexOf('<');
        if (lt >= 0) trimmed = trimmed[..lt];
        int dot = trimmed.LastIndexOf('.');
        if (dot >= 0) trimmed = trimmed[(dot + 1)..];
        return trimmed.Trim();
    }

    /// <summary>解包常见集合与可空类型以识别关联目标分类器名（如 <c>List&lt;Order&gt;</c> / <c>Order[]</c>）。</summary>
    private static string UnwrapCollectionType(string typeText)
    {
        string t = typeText.Trim().TrimEnd('?');
        if (t.EndsWith("[]", StringComparison.Ordinal)) return t[..^2].Trim();
        int lt = t.IndexOf('<');
        int gt = t.LastIndexOf('>');
        if (lt >= 0 && gt > lt)
        {
            string inner = t[(lt + 1)..gt].Trim();
            int comma = inner.LastIndexOf(',');
            return (comma >= 0 ? inner[(comma + 1)..] : inner).Trim().TrimEnd('?');
        }
        return t;
    }

    /// <summary>根据修饰符文本解析 UML 可见性级别。</summary>
    private static OomVisibility ParseVisibility(string modifiers, bool defaultPublic)
    {
        if (modifiers.Contains("private", StringComparison.Ordinal)) return OomVisibility.Private;
        if (modifiers.Contains("protected", StringComparison.Ordinal)) return OomVisibility.Protected;
        if (modifiers.Contains("internal", StringComparison.Ordinal)) return OomVisibility.Internal;
        if (modifiers.Contains("public", StringComparison.Ordinal)) return OomVisibility.Public;
        return defaultPublic ? OomVisibility.Public : OomVisibility.Private;
    }

    [GeneratedRegex(@"/\*[\s\S]*?\*/")]
    private static partial Regex BlockCommentRegex();

    [GeneratedRegex(@"//[^\r\n]*")]
    private static partial Regex LineCommentRegex();

    [GeneratedRegex(@"\b(?:namespace|package)\s+([A-Za-z_][A-Za-z0-9_.]*)")]
    private static partial Regex NamespaceRegex();

    [GeneratedRegex(@"(?<mods>(?:(?:export|public|private|protected|internal|abstract|sealed|static|partial|final)\s+)*)(?<kind>class|interface|enum)\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)(?:<[^>]+>)?(?<inherit>[^{;]*)\{")]
    private static partial Regex TypeHeaderRegex();

    [GeneratedRegex(@"\bextends\s+([^\{]+?)(?=\bimplements\b|$)")]
    private static partial Regex ExtendsRegex();

    [GeneratedRegex(@"\bimplements\s+([^\{]+)")]
    private static partial Regex ImplementsRegex();

    [GeneratedRegex(@"(?<mods>(?:(?:public|private|protected|internal|static|virtual|override|abstract|async|final|synchronized)\s+)*)(?<ret>[A-Za-z_][A-Za-z0-9_<>,\.\[\]\?\s]*?)\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\((?<params>[^\)]*)\)\s*(?:\{\s*\}|;)")]
    private static partial Regex CSharpJavaMethodRegex();

    [GeneratedRegex(@"(?<mods>(?:(?:public|private|protected|internal|static|readonly|final|virtual|override|required)\s+)*)(?<type>[A-Za-z_][A-Za-z0-9_<>,\.\[\]\?]*)\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*(?:\{\s*\}|;|\s*=[^;]+;)")]
    private static partial Regex CSharpJavaFieldOrPropRegex();

    [GeneratedRegex(@"(?<mods>(?:(?:public|private|protected|static|abstract|async)\s+)*)(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\((?<params>[^\)]*)\)\s*(?::\s*(?<ret>[A-Za-z_][A-Za-z0-9_<>,\.\[\]\|\s\?]*))?\s*(?:\{\s*\}|;)")]
    private static partial Regex TypeScriptMethodRegex();

    [GeneratedRegex(@"(?<mods>(?:(?:public|private|protected|static|readonly)\s+)*)(?<name>[A-Za-z_][A-Za-z0-9_]*)\??\s*:\s*(?<type>[A-Za-z_][A-Za-z0-9_<>,\.\[\]\|\s\?]*?)\s*(?:=[^;]+)?[;,]")]
    private static partial Regex TypeScriptFieldRegex();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex IdentifierRegex();
}
