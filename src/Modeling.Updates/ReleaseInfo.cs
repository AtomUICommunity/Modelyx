namespace Modeling.Updates;

/// <summary>从指定仓库筛选出的稳定发行及其当前平台包。包缺失时仍能访问发布页。</summary>
/// <param name="Version">稳定版的三段式版本号。</param>
/// <param name="Page">根据已验证标签生成的发布页。</param>
/// <param name="Package">仅在文件名、大小、来源和摘要均通过校验时提供。</param>
public sealed record ReleaseInfo(Version Version, Uri Page, ReleasePackage? Package);
