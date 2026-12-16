export function pickProjectDirectory() {
    const input = document.getElementById('modelyx-project-directory');
    if (!input || !('webkitdirectory' in input)) {
        return Promise.reject(new Error('当前浏览器不支持本地目录选择。'));
    }
    input.value = '';

    return new Promise((resolve, reject) => {
        const clearSelection = () => {
            input.removeEventListener('change', select);
            input.removeEventListener('cancel', cancel);
            input.value = '';
        };
        const complete = (value) => {
            clearSelection();
            resolve(value);
        };
        const select = () => complete(new Map(
            Array.from(input.files, file => [file.webkitRelativePath, file])
                .filter(([path]) => path && path.includes('/'))
        ));
        const cancel = () => complete(null);
        input.addEventListener('change', select, { once: true });
        input.addEventListener('cancel', cancel, { once: true });
        try {
            input.click();
        } catch (error) {
            clearSelection();
            reject(error);
        }
    });
}

export function getProjectDirectoryPaths(directory) {
    return JSON.stringify(Array.from(directory.keys()));
}

export async function readProjectDirectoryFile(directory, relativePath) {
    const file = directory.get(relativePath);
    if (!file) {
        throw new Error('所选目录中没有该文件。');
    }
    const bytes = new Uint8Array(await file.arrayBuffer());
    let encoding = 'utf-8';
    if (bytes[0] === 0xFF && bytes[1] === 0xFE) {
        encoding = 'utf-16le';
    } else if (bytes[0] === 0xFE && bytes[1] === 0xFF) {
        encoding = 'utf-16be';
    }
    return new TextDecoder(encoding).decode(bytes);
}
