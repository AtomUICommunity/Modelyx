// 每次操作只持有一个短事务。读写事务之间由 IndexedDB 排队，跨标签页也能发现旧草稿。
function openLibrary() {
    return new Promise((resolve, reject) => {
        const request = indexedDB.open('AtomPD.PersonalSettings', 1);
        request.onupgradeneeded = () => request.result.createObjectStore('settings');
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
    });
}

// 返回最后提交的个人字段定义，未创建时返回 null。
export async function readAuditLibrary() {
    const database = await openLibrary();
    try {
        return await new Promise((resolve, reject) => {
            const tx = database.transaction('settings', 'readonly');
            const read = tx.objectStore('settings').get('auditFields');
            tx.oncomplete = () => resolve(read.result ?? null);
            tx.onabort = () => reject(tx.error ?? new Error('读取审计字段库失败。'));
        });
    } finally {
        database.close();
    }
}

// 在同一事务中检查快照并写入。仅事务实际提交后报告成功。
export async function tryWriteAuditLibrary(expected, content) {
    const database = await openLibrary();
    try {
        return await new Promise((resolve, reject) => {
            const tx = database.transaction('settings', 'readwrite');
            const store = tx.objectStore('settings');
            const read = store.get('auditFields');
            let updated = false;
            read.onsuccess = () => {
                if ((read.result ?? null) === expected) {
                    store.put(content, 'auditFields');
                    updated = true;
                }
            };
            tx.oncomplete = () => resolve(updated);
            tx.onabort = () => reject(tx.error ?? new Error('保存审计字段库失败。'));
        });
    } finally {
        database.close();
    }
}
