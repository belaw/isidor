// Browser storage for the app, called from .NET through [JSImport] (see Services/BrowserStorage.cs).
//
// Saved videos are files in the Origin Private File System, a private folder per site that can hold
// gigabytes: "{video ID}~metadata.json" and "{video ID}~comments.json". Exports are ZIP archives of
// the same files, downloaded like any other file so that exporting works in every browser.
//
// File contents cross into .NET without JSON encoding: readFile() loads a file and returns its size,
// .NET allocates a buffer of that size and takeFile() copies the bytes into it. Writing works the
// same way the other way round, with stageFile() and writeFile().

import { createZip, readZip } from "./zip.js";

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

function countVideos(names) {
    return names.filter(name => name.endsWith("~comments.json")).length;
}

function download(blob, fileName) {
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = fileName;
    document.body.append(link);
    link.click();
    link.remove();
    // Firefox fails the download if the URL is revoked right away.
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
}

// Downloads every saved video as one ZIP archive. Returns the number of videos.
// onProgress gets the files packed so far and the total.
export async function exportFiles(onProgress) {
    const source = await getCacheDirectory();
    const names = (await listFiles()).split("\n").filter(Boolean);
    const files = [];
    for (const name of names) files.push(await (await source.getFileHandle(name)).getFile());
    const zip = await createZip(files, onProgress);

    const today = new Date();
    const date = [today.getFullYear(), today.getMonth() + 1, today.getDate()]
        .map(part => String(part).padStart(2, "0")).join("-");
    download(zip, `Isidor export ${date}.zip`);
    return countVideos(names);
}

// Opens the file picker of a <input type="file">; importFiles() runs when files are chosen.
export function openFilePicker(inputId) {
    document.getElementById(inputId).click();
}

// Copies the saved videos from the files chosen in a <input type="file">, replacing videos that are already
// saved: exported ZIP archives, or the files of an export that was unzipped. Other files are ignored.
// Returns the number of videos copied. onProgress gets the files copied so far and the total.
export async function importFiles(inputId, onProgress) {
    const input = document.getElementById(inputId);
    const chosen = [...input.files];
    input.value = "";

    // Archives made from an unzipped export again may keep the files in a folder.
    const sources = new Map();
    for (const file of chosen) {
        if (cacheFileName.test(file.name)) {
            sources.set(file.name, async () => file.stream());
        } else if (/\.zip$/i.test(file.name)) {
            for (const entry of await readZip(file)) {
                const name = entry.name.split(/[\\/]/).pop();
                if (cacheFileName.test(name)) sources.set(name, entry.open);
            }
        }
    }

    await requestPersistence();
    const target = await getCacheDirectory();
    for (const [index, [name, open]] of [...sources].entries()) {
        onProgress(index, sources.size);
        const contents = await open();
        const writable = await (await target.getFileHandle(name, { create: true })).createWritable();
        await contents.pipeTo(writable);
    }
    onProgress(sources.size, sources.size);
    return countVideos([...sources.keys()]);
}
