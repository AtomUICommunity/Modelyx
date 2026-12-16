import { dotnet } from './_framework/dotnet.js';
import { readAuditLibrary, tryWriteAuditLibrary } from './audit-library.js';
import { pickProjectDirectory, getProjectDirectoryPaths, readProjectDirectoryFile } from './project-directory.js';

const isBrowser = typeof window !== 'undefined';
if (!isBrowser) {
    throw new Error('Expected to be running in a browser environment.');
}

const splash = document.getElementById('avalonia-splash');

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
        readAppearance() {
            try { return localStorage.getItem('modelyx.appearance.v1'); }
            catch { return null; }
        },
        writeAppearance(json) {
            try { localStorage.setItem('modelyx.appearance.v1', json); return true; }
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
        message.textContent = '工作台启动失败。请刷新页面后重试。';
        message.setAttribute('role', 'alert');
    }

    splash?.querySelector('.splash-bar')?.remove();
    throw error;
}
