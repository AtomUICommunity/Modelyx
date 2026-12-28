using System.Xml.Linq;
using Modeling.Domain.Shared;
using Modeling.Domain.Workspace;

namespace Modeling.Persistence.Workspace;

/// <summary>
/// 提供 兼容的 <c>.sws</c> 工作空间文件序列化与反序列化服务。
/// </summary>
public sealed class SwsWorkspaceSerializer
{
    /// <summary>
    /// 初始化 <c>.sws</c> 工作空间序列化器实例。
    /// </summary>
    public SwsWorkspaceSerializer()
    {
    }

    /// <summary>
    /// 将工作空间模型序列化为 兼容的 <c>.sws</c> XML 文本。
    /// </summary>
    /// <param name="workspace">待保存的工作空间模型。</param>
    /// <param name="workspaceDirectory">可选工作空间文件所在目录；提供时自动将同盘路径转为相对路径以便跨机共享。</param>
    /// <returns>UTF-8 格式化的 <c>.sws</c> XML 文本。</returns>
    public string Serialize(WorkspaceFileModel workspace, string? workspaceDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        XElement local = new(
            "Local",
            new XAttribute("Expanded", "Yes"),
            new XAttribute("Name", string.IsNullOrWhiteSpace(workspace.Name) ? "Workspace" : workspace.Name));

        Dictionary<string, XElement> folderElements = new(StringComparer.OrdinalIgnoreCase);
        foreach (string folderPath in workspace.Folders)
        {
            GetOrCreateFolderElement(local, folderPath, folderElements);
        }

        for (int index = 0; index < workspace.Models.Count; index++)
        {
            WorkspaceModelEntry entry = workspace.Models[index];
            string url = FormatUrl(entry.FilePath, workspaceDirectory);
            string idText = string.IsNullOrWhiteSpace(entry.ModelId)
                ? $"{{{Guid.NewGuid().ToString("D").ToUpperInvariant()}}}"
                : FormatGuidBraces(entry.ModelId);

            XElement modelEl = new(
                "Model",
                new XAttribute("Expanded", entry.IsExpanded ? "Yes" : "No"),
                new XAttribute("ID", idText),
                new XAttribute("Name", entry.Name),
                new XAttribute("Type", MapModelKindToGuid(entry.Kind)),
                new XAttribute("URL", url));

            if (index == workspace.ActiveModelIndex)
            {
                modelEl.Add(new XAttribute("Selected", "Yes"));
            }

            XElement targetContainer = GetOrCreateFolderElement(local, entry.FolderPath, folderElements) ?? local;
            targetContainer.Add(modelEl);
        }

        XDocument document = new(
            new XDeclaration("1.0", "UTF-8", null),
            new XProcessingInstruction("PowerDesigner", "signature=\"Workspace\" version=\"16.6.6.5643\""),
            new XElement("Workspace", local));

        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + document;
    }

    /// <summary>
    /// 从 <c>.sws</c> XML 文本反序列化工作空间模型。
    /// </summary>
    /// <param name="xmlContent"><c>.sws</c> XML 内容。</param>
    /// <param name="workspaceDirectory">可选 <c>.sws</c> 文件所在目录，用于解析相对 <c>URL</c>。</param>
    /// <returns>还原后的工作空间模型。</returns>
    public WorkspaceFileModel Deserialize(string xmlContent, string? workspaceDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(xmlContent);

        XDocument document = XDocument.Parse(xmlContent);
        XElement? workspaceEl = document.Root;
        if (workspaceEl is null || !string.Equals(workspaceEl.Name.LocalName, "Workspace", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("无效的工作空间（.sws）文件：缺少 <Workspace> 根节点。");
        }

        XElement? localEl = workspaceEl.Elements().FirstOrDefault(e =>
            string.Equals(e.Name.LocalName, "Local", StringComparison.OrdinalIgnoreCase));

        WorkspaceFileModel result = new()
        {
            Name = localEl?.Attribute("Name")?.Value ?? "Workspace"
        };

        HashSet<string> recordedFolders = new(StringComparer.OrdinalIgnoreCase);
        TraverseWorkspaceContainer(localEl ?? workspaceEl, string.Empty, workspaceDirectory, result, recordedFolders);

        return result;
    }

    /// <summary>
    /// 在 <c>&lt;Local&gt;</c> 容器下按路径逐级查找或创建 <c>&lt;Folder&gt;</c> 节点。
    /// </summary>
    /// <param name="local">工作空间本地根节点。</param>
    /// <param name="folderPath">以 <c>/</c> 分隔的多级目录路径。</param>
    /// <param name="folderElements">已创建目录节点缓存表。</param>
    /// <returns>末级目录对应的 <see cref="XElement"/>；路径为空时返回 <c>null</c>。</returns>
    private static XElement? GetOrCreateFolderElement(
        XElement local,
        string? folderPath,
        Dictionary<string, XElement> folderElements)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return null;
        }

        string[] segments = folderPath
            .Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length == 0)
        {
            return null;
        }

        XElement parent = local;
        string currentPath = string.Empty;
        foreach (string segment in segments)
        {
            currentPath = string.IsNullOrEmpty(currentPath) ? segment : $"{currentPath}/{segment}";
            if (!folderElements.TryGetValue(currentPath, out XElement? folderEl))
            {
                folderEl = new XElement(
                    "Folder",
                    new XAttribute("Expanded", "Yes"),
                    new XAttribute("Name", segment));
                parent.Add(folderEl);
                folderElements[currentPath] = folderEl;
            }

            parent = folderEl;
        }

        return parent;
    }

    /// <summary>
    /// 递归遍历工作空间容器中的嵌套 <c>&lt;Folder&gt;</c> 与 <c>&lt;Model&gt;</c> 元素，完整还原目录树与模型归属。
    /// </summary>
    /// <param name="container">当前遍历的 XML 容器节点。</param>
    /// <param name="currentFolderPath">当前所处的多级目录路径。</param>
    /// <param name="workspaceDirectory">可选工作空间文件目录。</param>
    /// <param name="result">待填充的工作空间模型。</param>
    /// <param name="recordedFolders">已记录的目录去重集合。</param>
    private static void TraverseWorkspaceContainer(
        XElement container,
        string currentFolderPath,
        string? workspaceDirectory,
        WorkspaceFileModel result,
        HashSet<string> recordedFolders)
    {
        foreach (XElement child in container.Elements())
        {
            if (string.Equals(child.Name.LocalName, "Folder", StringComparison.OrdinalIgnoreCase))
            {
                string folderName = (child.Attribute("Name")?.Value ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(folderName))
                {
                    folderName = "Folder";
                }

                string nextPath = string.IsNullOrEmpty(currentFolderPath)
                    ? folderName
                    : $"{currentFolderPath}/{folderName}";
                if (recordedFolders.Add(nextPath))
                {
                    result.Folders.Add(nextPath);
                }

                TraverseWorkspaceContainer(child, nextPath, workspaceDirectory, result, recordedFolders);
                continue;
            }

            if (string.Equals(child.Name.LocalName, "Model", StringComparison.OrdinalIgnoreCase))
            {
                string rawUrl = child.Attribute("URL")?.Value ?? string.Empty;
                string resolvedPath = ResolveUrl(rawUrl, workspaceDirectory);
                string name = child.Attribute("Name")?.Value ?? Path.GetFileNameWithoutExtension(resolvedPath);
                string typeGuid = child.Attribute("Type")?.Value ?? string.Empty;
                string rawId = (child.Attribute("ID")?.Value ?? string.Empty).Trim('{', '}');
                bool expanded = !string.Equals(child.Attribute("Expanded")?.Value, "No", StringComparison.OrdinalIgnoreCase);

                int index = result.Models.Count;
                result.Models.Add(new WorkspaceModelEntry
                {
                    Name = name,
                    FilePath = resolvedPath,
                    Kind = MapGuidToModelKind(typeGuid, resolvedPath),
                    ModelId = rawId,
                    IsExpanded = expanded,
                    FolderPath = currentFolderPath
                });

                if (string.Equals(child.Attribute("Selected")?.Value, "Yes", StringComparison.OrdinalIgnoreCase))
                {
                    result.ActiveModelIndex = index;
                }

                continue;
            }

            // 兼容其它包裹节点，继续向下提取模型定义
            TraverseWorkspaceContainer(child, currentFolderPath, workspaceDirectory, result, recordedFolders);
        }
    }

    /// <summary>
    /// 格式化待写入 <c>.sws</c> 的模型文件路径（若与工作空间同目录则输出相对路径）。
    /// </summary>
    /// <param name="filePath">模型文件路径。</param>
    /// <param name="workspaceDirectory">工作空间所在目录。</param>
    /// <returns>标准化后的路径字符串。</returns>
    private static string FormatUrl(string filePath, string? workspaceDirectory)
    {
        if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(workspaceDirectory))
        {
            return filePath;
        }

        try
        {
            string fullFile = Path.GetFullPath(filePath);
            string fullDir = Path.GetFullPath(workspaceDirectory);
            if (string.Equals(Path.GetPathRoot(fullFile), Path.GetPathRoot(fullDir), StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetRelativePath(fullDir, fullFile);
            }
        }
        catch
        {
            // 非法或虚拟路径直接保留原值
        }

        return filePath;
    }

    /// <summary>
    /// 解析 <c>.sws</c> 中保存的模型 <c>URL</c> 为可用本地路径。
    /// </summary>
    /// <param name="rawUrl">原始 <c>URL</c> 属性值。</param>
    /// <param name="workspaceDirectory">工作空间目录。</param>
    /// <returns>解析后的本地文件路径。</returns>
    private static string ResolveUrl(string rawUrl, string? workspaceDirectory)
    {
        string cleaned = rawUrl.Trim();
        // 由平台解析盘符、Unix 根目录和百分号转义，避免去掉 file:/// 后丢失根斜杠。
        if (cleaned.StartsWith("file:///", StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(cleaned, UriKind.Absolute, out var uri) && uri.IsFile)
            return uri.LocalPath;

        if (string.IsNullOrWhiteSpace(cleaned) || string.IsNullOrWhiteSpace(workspaceDirectory) || Path.IsPathRooted(cleaned))
        {
            return cleaned;
        }

        return Path.GetFullPath(Path.Combine(workspaceDirectory, cleaned));
    }

    /// <summary>
    /// 为模型标识补全源文件 花括号格式。
    /// </summary>
    /// <param name="modelId">原始模型标识。</param>
    /// <returns>带花括号的大写标识。</returns>
    private static string FormatGuidBraces(string modelId)
    {
        string trimmed = modelId.Trim('{', '}');
        return $"{{{trimmed.ToUpperInvariant()}}}";
    }

    /// <summary>
    /// 将内部模型类型映射为源文件 类型 GUID。
    /// </summary>
    /// <param name="kind">领域模型类型。</param>
    /// <returns>类型 GUID 字符串。</returns>
    private static string MapModelKindToGuid(ModelKind kind) => kind switch
    {
        ModelKind.Conceptual => "{1E597170-9350-11D1-AB3C-0020AF71E433}",
        ModelKind.Logical => "{5F45F978-C4F3-4E35-A3FC-AF3318663A0F}",
        ModelKind.BusinessProcess => "{3D3C409C-B60D-430E-A1C4-B880653AC634}",
        ModelKind.ObjectOriented => "{18112060-1A4B-11D1-83D9-444553540000}",
        ModelKind.XmlSchema => "{1DA3F7B5-F1B6-4847-8D9D-DF94B05D4B3B}",
        ModelKind.EnterpriseArchitecture => "{7C6C1F58-59C2-4D9E-A5E1-70E6A4C1E6D2}",
        ModelKind.Requirements => "{D2207094-4004-4F92-92A1-443E0C6034B4}",
        ModelKind.DataMovement => "{E8917464-5633-4F24-964B-486762141E2E}",
        ModelKind.Project => "{FF4B6538-9856-42CF-B9B9-304ED241CEAA}",
        _ => "{CDE44E21-9669-11D1-9914-006097355D9B}"
    };

    /// <summary>
    /// 根据源文件类型 GUID 与文件扩展名推断领域模型类型。
    /// </summary>
    /// <param name="typeGuid">源文件 <c>Type</c> 属性。</param>
    /// <param name="path">模型文件路径。</param>
    /// <returns>对应的 <see cref="ModelKind"/>。</returns>
    private static ModelKind MapGuidToModelKind(string typeGuid, string path)
    {
        string normalized = typeGuid.Trim().ToUpperInvariant();
        if (normalized == "{1E597170-9350-11D1-AB3C-0020AF71E433}") return ModelKind.Conceptual;
        if (normalized == "{5F45F978-C4F3-4E35-A3FC-AF3318663A0F}") return ModelKind.Logical;
        if (normalized == "{3D3C409C-B60D-430E-A1C4-B880653AC634}") return ModelKind.BusinessProcess;
        if (normalized == "{18112060-1A4B-11D1-83D9-444553540000}") return ModelKind.ObjectOriented;
        if (normalized == "{FF4B6538-9856-42CF-B9B9-304ED241CEAA}") return ModelKind.Project;
        if (normalized == "{D2207094-4004-4F92-92A1-443E0C6034B4}") return ModelKind.Requirements;

        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".cdm" => ModelKind.Conceptual,
            ".ldm" => ModelKind.Logical,
            ".bpm" => ModelKind.BusinessProcess,
            ".oom" => ModelKind.ObjectOriented,
            ".xsm" => ModelKind.XmlSchema,
            ".eam" => ModelKind.EnterpriseArchitecture,
            ".rqm" => ModelKind.Requirements,
            ".dmm" => ModelKind.DataMovement,
            ".prj" => ModelKind.Project,
            _ => ModelKind.Physical
        };
    }
}
