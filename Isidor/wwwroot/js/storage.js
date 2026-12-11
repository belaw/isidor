// Browser storage for the app, called from .NET through [JSImport] (see Services/BrowserStorage.cs).
//
// Saved videos are files in the Origin Private File System, a private folder per site that can hold
// gigabytes: "{video ID}~metadata.json" and "{video ID}~comments.json". Exports are plain folders
// with the same files, so importing and exporting are straight file copies.
//
// File contents cross into .NET without JSON encoding: readFile() loads a file and returns its size,
// .NET allocates a buffer of that size and takeFile() copies the bytes into it. Writing works the
// same way the other way round, with stageFile() and writeFile().

const cacheFileName = /^[A-Za-z0-9_-]{11}~(comments|metadata)\.json$/;
const loaded = new Map();
const staged = new Map();
let cacheDirectory;

function getCacheDirectory() {
    return cacheDirectory ??= navigator.storage.getDirectory()
        .then(root => root.getDirectoryHandle("cache", { create: true }));
}

export async function readFile(name) {
    let file;
    try {
        file = await (await (await getCacheDirectory()).getFileHandle(name)).getFile();
    } catch (error) {
        if (error.name === "NotFoundError") return -1;
        throw error;
    }
    const bytes = new Uint8Array(await file.arrayBuffer());
    loaded.set(name, bytes);
    return bytes.length;
}

export async function fileExists(name) {
    try {
        await (await getCacheDirectory()).getFileHandle(name);
        return true;
    } catch (error) {
        if (error.name === "NotFoundError") return false;
        throw error;
    }
}

export async function getLastModified(name) {
    try {
        return (await (await (await getCacheDirectory()).getFileHandle(name)).getFile()).lastModified;
    } catch (error) {
        if (error.name === "NotFoundError") return -1;
        throw error;
    }
}

export function takeFile(name, buffer) {
    buffer.set(loaded.get(name));
    loaded.delete(name);
}

export function stageFile(name, buffer) {
    staged.set(name, buffer.slice());
}

export async function writeFile(name) {
    const bytes = staged.get(name);
    staged.delete(name);
    const handle = await (await getCacheDirectory()).getFileHandle(name, { create: true });
    const writable = await handle.createWritable();
    await writable.write(bytes);
    await writable.close();
}

export async function listFiles() {
    const names = [];
    for await (const name of (await getCacheDirectory()).keys()) {
        if (cacheFileName.test(name)) names.push(name);
    }
    return names.join("\n");
}

export async function getStorageUsage() {
    return (await navigator.storage.estimate()).usage ?? 0;
}

// Asks the browser not to clear saved videos when disk space runs low.
export async function requestPersistence() {
    return await navigator.storage.persisted() || await navigator.storage.persist();
}

export function getSetting(key) {
    return localStorage.getItem(key);
}

export function setSetting(key, value) {
    if (value) localStorage.setItem(key, value);
    else localStorage.removeItem(key);
}

export function canExport() {
    return "showDirectoryPicker" in window;
}

function countVideos(names) {
    return names.filter(name => name.endsWith("~comments.json")).length;
}

// Copies every saved video into a folder the user picks. Returns the number of videos copied,
// or -1 if the user closed the folder picker.
export async function exportFiles(onProgress) {
    let target;
    try {
        target = await window.showDirectoryPicker({ id: "isidor-export", mode: "readwrite" });
    } catch (error) {
        if (error.name === "AbortError") return -1;
        throw error;
    }

    const source = await getCacheDirectory();
    const names = (await listFiles()).split("\n").filter(Boolean);
    for (const [index, name] of names.entries()) {
        onProgress(index, names.length);
        const file = await (await source.getFileHandle(name)).getFile();
        const writable = await (await target.getFileHandle(name, { create: true })).createWritable();
        await file.stream().pipeTo(writable);
    }
    onProgress(names.length, names.length);
    return countVideos(names);
}

// Opens the folder picker of a <input type="file" webkitdirectory>; importFiles() runs when a folder is chosen.
export function openFolderPicker(inputId) {
    document.getElementById(inputId).click();
}

// Copies the saved videos from the folder chosen in a <input type="file" webkitdirectory>,
// replacing videos that are already saved. Other files are ignored. Returns the number of videos copied.
export async function importFiles(inputId, onProgress) {
    const input = document.getElementById(inputId);
    const files = [...input.files].filter(file => cacheFileName.test(file.name));
    input.value = "";

    await requestPersistence();
    const target = await getCacheDirectory();
    for (const [index, file] of files.entries()) {
        onProgress(index, files.length);
        const writable = await (await target.getFileHandle(file.name, { create: true })).createWritable();
        await file.stream().pipeTo(writable);
    }
    onProgress(files.length, files.length);
    return countVideos(files.map(file => file.name));
}
