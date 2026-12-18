using Modeling.Domain.Documents;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    private bool IsLinkedNativePdm(ModelDocument doc) =>
        doc.Kind == ModelKind.Physical && doc.GeneratedFromDocumentId == null &&
        Guid.TryParse(doc.Id, out var id) && CurrentDocument.NativePdmTargets.ContainsKey(id.ToString("D"));

    // 只发现已打开的会话和源文件同目录的本地成员，不根据 XML 中的绝对路径访问外部文件。
    private void AddNativePdmTargets(List<PdmGenerationTarget> options)
    {
        if (GenerationSourceKind == ModelKind.Physical || CurrentDocument.NativePdmTargets.Count == 0) return;
        foreach (var vm in Workspace.Documents.Where(v => v != this && v.SharedOrigin == SharedOrigin &&
                     v._isSharedWorkingCopy == _isSharedWorkingCopy && IsLinkedNativePdm(v.CurrentDocument)))
        {
            string? path = vm._nativePath ?? vm.SharedRelativePath;
            options.Add(new($"更新 · {vm.DocumentDisplayName}（已有 PDM）", vm, path, vm.CurrentDocument.Id, true));
        }

        if (SharedOrigin != null || _isSharedWorkingCopy || OperatingSystem.IsBrowser() ||
            _nativePath == null || !Path.IsPathFullyQualified(_nativePath)) return;
        string folder = Path.GetDirectoryName(_nativePath)!;
        foreach (var (id, url) in CurrentDocument.NativePdmTargets)
        {
            string name = url.Replace('\\', '/').Split('/').Last();
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !name.EndsWith(".pdm", StringComparison.OrdinalIgnoreCase)) continue;
            string path = Path.Combine(folder, name);
            if (!File.Exists(path) || Workspace.Documents.Any(v => SamePath(v._sourceFile, path)) ||
                options.Any(o => SamePath(o.Path, path)) ||
                CurrentDocument.NativePdmTargets.Values.Count(value =>
                    SamePath(value.Replace('\\', '/').Split('/').Last(), name)) != 1) continue;
            options.Add(new($"更新 · {name}（已有 PDM）", null, path, id, true));
        }
    }

    private async Task<WorkbenchViewModel?> ResolveNativePdmAsync(PdmGenerationTarget choice)
    {
        bool Matches(ModelDocument doc) => IsLinkedNativePdm(doc) &&
            Guid.TryParse(choice.DocumentId, out var expected) && Guid.Parse(doc.Id) == expected;
        if (choice.Editor is { } open && Workspace.Documents.Contains(open) &&
            open.SharedOrigin == SharedOrigin && Matches(open.CurrentDocument)) return open;
        if (choice.Editor == null && choice.Path is { } path && SharedOrigin == null && !OperatingSystem.IsBrowser())
        {
            try
            {
                string xml = await ReadModelFileAsync(path);
                if (!IsModelGenerationOpen || SelectedPdmTarget != choice || !Workspace.Documents.Contains(this)) return null;
                var loaded = _pdImporter.ImportFromXml(xml, Path.GetFileName(path));
                if (loaded.Document is { } doc && Matches(doc) && !Workspace.Documents.Any(v => SamePath(v._sourceFile, path)))
                    return OpenDocument(doc, path, null, loaded.Diagnostics, Workspace.GetDocumentFolderId(this), prepare: vm =>
                    {
                        vm._nativeBaseline = vm.CurrentDocument;
                        vm._nativeContent = xml;
                        vm._nativePath = path;
                        vm._saveInNativeFormat = true;
                    });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                ModelGenerationError = $"无法读取已有 PDM。{ex.Message}";
                return null;
            }
        }
        ModelGenerationError = "已有 PDM 已关闭或模型标识不匹配，请重新打开生成向导并确认目标。";
        return null;
    }
}
