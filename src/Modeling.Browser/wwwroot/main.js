import { dotnet } from './_framework/dotnet.js';
import { readAuditLibrary, tryWriteAuditLibrary } from './audit-library.js';
import { pickProjectDirectory, getProjectDirectoryPaths, readProjectDirectoryFile } from './project-directory.js';

const isBrowser = typeof window !== 'undefined';
if (!isBrowser) {
    throw new Error('Expected to be running in a browser environment.');
}

const splash = document.getElementById('avalonia-splash');
const appearanceKey = 'modelyx.appearance.v1';

function readAppearance() {
    try { return localStorage.getItem(appearanceKey); }
    catch { return null; }
}

function applyLanguage(json) {
    let language;
    try { language = JSON.parse(json)?.Language; }
    catch { /* The workbench will offer first-run setup. */ }
    const english = language === 'en-US';
    const japanese = language === 'ja-JP';
    document.documentElement.lang = english || japanese ? language : 'zh-CN';
    const title = english ? 'Cross-platform data modeling workbench'
        : japanese ? 'クロスプラットフォーム データモデリング環境' : '跨平台数据建模工作台';
    document.title = `Modelyx · ${title} (WebAssembly)`;
    const heading = splash?.querySelector('h1');
    const message = splash?.querySelector('p');
    if (heading) heading.textContent = title;
    if (message && (english || japanese)) message.textContent = english
        ? 'Loading .NET 10 WebAssembly and AtomUI…'
        : '.NET 10 WebAssembly と AtomUI を読み込んでいます…';
}

applyLanguage(readAppearance());

function downloadTextFile(fileName, content) {
    downloadFile(fileName, new Blob([content], { type: 'text/plain;charset=utf-8' }));
}

function downloadBinaryFile(fileName, mediaType, content) {
    const bytes = content instanceof Uint8Array ? content : Uint8Array.from(content);
    downloadFile(fileName, new Blob([bytes], { type: mediaType }));
}

function downloadFile(fileName, blob) {
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = fileName;
    link.hidden = true;
    document.body.appendChild(link);
    try {
        link.click();
    } finally {
        link.remove();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
    }
}

try {
    const dotnetRuntime = await dotnet
        .withDiagnosticTracing(false)
        .withApplicationArgumentsFromQuery()
        .create();

    dotnetRuntime.setModuleImports('modeling.browser.storage', {
        readAppearance,
        writeAppearance(json) {
            applyLanguage(json);
            try { localStorage.setItem(appearanceKey, json); return true; }
            catch { return false; }
        },
        downloadTextFile, downloadBinaryFile, readAuditLibrary, tryWriteAuditLibrary,
        pickProjectDirectory, getProjectDirectoryPaths, readProjectDirectoryFile
    });
    const config = dotnetRuntime.getConfig();
    await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
    splash?.remove();
} catch (error) {
    const message = splash?.querySelector('p');
    if (message) {
        message.textContent = document.documentElement.lang === 'en-US'
            ? 'The workbench could not start. Refresh the page to try again.'
            : document.documentElement.lang === 'ja-JP'
                ? '起動に失敗しました。ページを再読み込みしてください。'
                : '工作台启动失败。请刷新页面后重试。';
        message.setAttribute('role', 'alert');
    }

    splash?.querySelector('.splash-bar')?.remove();
    throw error;
}
