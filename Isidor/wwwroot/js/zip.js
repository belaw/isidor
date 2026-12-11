// ZIP archives for exports and imports, without a library.
//
// Exports store files uncompressed: the archive is a Blob put together from small headers and the saved
// files themselves, so the browser can write it to disk without holding the videos in memory. Archives
// and files of 4 GB or more use the ZIP64 extensions. Imports read stored and deflated files, so an
// archive made again with the operating system's zip tool works too.

const max32 = 0xFFFFFFFF;
const max16 = 0xFFFF;
// Values from these up go in the ZIP64 fields, with all ones in the 32-bit and 16-bit fields.
const limit32 = max32;
const limit16 = max16;
const fit32 = value => value >= limit32 ? max32 : value;
const fit16 = value => value >= limit16 ? max16 : value;
const encoder = new TextEncoder();
const decoder = new TextDecoder();

const crcTable = new Uint32Array(256).map((_, n) => {
    let crc = n;
    for (let bit = 0; bit < 8; bit++) crc = crc & 1 ? 0xEDB88320 ^ (crc >>> 1) : crc >>> 1;
    return crc;
});

async function crc32(blob) {
    let crc = max32;
    const reader = blob.stream().getReader();
    for (let chunk; !(chunk = await reader.read()).done;) {
        const bytes = chunk.value;
        for (let index = 0; index < bytes.length; index++) crc = crcTable[(crc ^ bytes[index]) & 0xFF] ^ (crc >>> 8);
    }
    return (crc ^ max32) >>> 0;
}

function dosDateTime(milliseconds) {
    const date = new Date(milliseconds);
    const year = Math.min(Math.max(date.getFullYear(), 1980), 2107);
    return {
        time: (date.getHours() << 11) | (date.getMinutes() << 5) | (date.getSeconds() >> 1),
        date: ((year - 1980) << 9) | ((date.getMonth() + 1) << 5) | date.getDate()
    };
}

// Writes the ZIP64 extra field for the values that don't fit in their 32-bit fields, if any.
function writeZip64Extra(view, position, values) {
    if (values.length === 0) return;
    view.setUint16(position, 0x0001, true);
    view.setUint16(position + 2, values.length * 8, true);
    values.forEach((value, index) => view.setBigUint64(position + 4 + index * 8, BigInt(value), true));
}

function localHeader(entry) {
    // The local header's ZIP64 field must hold both sizes.
    const zip64 = entry.size >= limit32 ? [entry.size, entry.size] : [];
    const extraLength = zip64.length ? 4 + zip64.length * 8 : 0;
    const view = new DataView(new ArrayBuffer(30 + entry.name.length + extraLength));
    view.setUint32(0, 0x04034B50, true);
    view.setUint16(4, zip64.length ? 45 : 20, true);
    view.setUint16(6, 0x0800, true); // Names are UTF-8.
    view.setUint16(8, 0, true); // Stored.
    view.setUint16(10, entry.time, true);
    view.setUint16(12, entry.date, true);
    view.setUint32(14, entry.crc, true);
    view.setUint32(18, fit32(entry.size), true);
    view.setUint32(22, fit32(entry.size), true);
    view.setUint16(26, entry.name.length, true);
    view.setUint16(28, extraLength, true);
    new Uint8Array(view.buffer).set(entry.name, 30);
    writeZip64Extra(view, 30 + entry.name.length, zip64);
    return view.buffer;
}

function centralHeader(entry) {
    const zip64 = [
        ...(entry.size >= limit32 ? [entry.size, entry.size] : []),
        ...(entry.offset >= limit32 ? [entry.offset] : [])
    ];
    const extraLength = zip64.length ? 4 + zip64.length * 8 : 0;
    const view = new DataView(new ArrayBuffer(46 + entry.name.length + extraLength));
    view.setUint32(0, 0x02014B50, true);
    view.setUint16(4, 45, true);
    view.setUint16(6, zip64.length ? 45 : 20, true);
    view.setUint16(8, 0x0800, true);
    view.setUint16(10, 0, true);
    view.setUint16(12, entry.time, true);
    view.setUint16(14, entry.date, true);
    view.setUint32(16, entry.crc, true);
    view.setUint32(20, fit32(entry.size), true);
    view.setUint32(24, fit32(entry.size), true);
    view.setUint16(28, entry.name.length, true);
    view.setUint16(30, extraLength, true);
    view.setUint32(42, fit32(entry.offset), true);
    new Uint8Array(view.buffer).set(entry.name, 46);
    writeZip64Extra(view, 46 + entry.name.length, zip64);
    return view.buffer;
}

function endOfCentralDirectory(count, size, offset) {
    const zip64 = count >= limit16 || size >= limit32 || offset >= limit32;
    const view = new DataView(new ArrayBuffer(zip64 ? 56 + 20 + 22 : 22));
    let position = 0;
    if (zip64) {
        view.setUint32(0, 0x06064B50, true);
        view.setBigUint64(4, 44n, true);
        view.setUint16(12, 45, true);
        view.setUint16(14, 45, true);
        view.setBigUint64(24, BigInt(count), true);
        view.setBigUint64(32, BigInt(count), true);
        view.setBigUint64(40, BigInt(size), true);
        view.setBigUint64(48, BigInt(offset), true);
        view.setUint32(56, 0x07064B50, true);
        view.setBigUint64(64, BigInt(offset + size), true);
        view.setUint32(72, 1, true);
        position = 76;
    }
    view.setUint32(position, 0x06054B50, true);
    view.setUint16(position + 8, fit16(count), true);
    view.setUint16(position + 10, fit16(count), true);
    view.setUint32(position + 12, fit32(size), true);
    view.setUint32(position + 16, fit32(offset), true);
    return view.buffer;
}

/**
 * Packs files into an uncompressed ZIP archive. onProgress gets the files packed so far and the total.
 * @param {File[]} files
 */
export async function createZip(files, onProgress) {
    const parts = [];
    const central = [];
    let offset = 0;
    for (const [index, file] of files.entries()) {
        onProgress(index, files.length);
        const entry = {
            name: encoder.encode(file.name),
            size: file.size,
            crc: await crc32(file),
            offset,
            ...dosDateTime(file.lastModified)
        };
        const header = localHeader(entry);
        parts.push(header, file);
        central.push(centralHeader(entry));
        offset += header.byteLength + file.size;
    }
    const centralSize = central.reduce((sum, header) => sum + header.byteLength, 0);
    parts.push(...central, endOfCentralDirectory(files.length, centralSize, offset));
    onProgress(files.length, files.length);
    return new Blob(parts, { type: "application/zip" });
}

const notZip = name => new Error(`${name} isn't a ZIP file, or it's damaged.`);

async function readBytes(blob, start, end) {
    return new DataView(await blob.slice(start, end).arrayBuffer());
}

/**
 * Lists the files in a ZIP archive, each with its name and a function that opens its contents as a stream.
 * @param {File} file
 */
export async function readZip(file) {
    // The end of the central directory is the last record, followed only by a comment of up to 64 KB.
    const tailStart = Math.max(0, file.size - 22 - max16);
    const tail = await readBytes(file, tailStart, file.size);
    let end = tail.byteLength - 22;
    while (end >= 0 && tail.getUint32(end, true) !== 0x06054B50) end--;
    if (end < 0) throw notZip(file.name);

    let count = tail.getUint16(end + 10, true);
    let size = tail.getUint32(end + 12, true);
    let offset = tail.getUint32(end + 16, true);
    if (end >= 20 && tail.getUint32(end - 20, true) === 0x07064B50) {
        const recordOffset = Number(tail.getBigUint64(end - 12, true));
        const record = await readBytes(file, recordOffset, recordOffset + 56);
        if (record.getUint32(0, true) !== 0x06064B50) throw notZip(file.name);
        count = Number(record.getBigUint64(32, true));
        size = Number(record.getBigUint64(40, true));
        offset = Number(record.getBigUint64(48, true));
    }

    const directory = await readBytes(file, offset, offset + size);
    const entries = [];
    for (let position = 0, index = 0; index < count; index++) {
        if (position + 46 > directory.byteLength || directory.getUint32(position, true) !== 0x02014B50) {
            throw notZip(file.name);
        }
        const flags = directory.getUint16(position + 8, true);
        const method = directory.getUint16(position + 10, true);
        let compressedSize = directory.getUint32(position + 20, true);
        let uncompressedSize = directory.getUint32(position + 24, true);
        const nameLength = directory.getUint16(position + 28, true);
        const extraLength = directory.getUint16(position + 30, true);
        const commentLength = directory.getUint16(position + 32, true);
        let headerOffset = directory.getUint32(position + 42, true);
        const name = decoder.decode(new Uint8Array(directory.buffer, position + 46, nameLength));

        // A ZIP64 field holds, in this order, the values whose 32-bit fields are all ones.
        for (let extra = position + 46 + nameLength, extraEnd = extra + extraLength; extra + 4 <= extraEnd;) {
            const id = directory.getUint16(extra, true);
            const length = directory.getUint16(extra + 2, true);
            if (id === 0x0001) {
                let value = extra + 4;
                const next = () => Number(directory.getBigUint64((value += 8) - 8, true));
                if (uncompressedSize === max32) uncompressedSize = next();
                if (compressedSize === max32) compressedSize = next();
                if (headerOffset === max32) headerOffset = next();
            }
            extra += 4 + length;
        }

        if (!name.endsWith("/")) {
            entries.push({
                name,
                open: () => openEntry(file, name, flags, method, headerOffset, compressedSize)
            });
        }
        position += 46 + nameLength + extraLength + commentLength;
    }
    return entries;
}

async function openEntry(file, name, flags, method, headerOffset, compressedSize) {
    if (flags & 0x0001) throw new Error(`${name} in ${file.name} is encrypted.`);
    const header = await readBytes(file, headerOffset, headerOffset + 30);
    if (header.getUint32(0, true) !== 0x04034B50) throw notZip(file.name);
    const start = headerOffset + 30 + header.getUint16(26, true) + header.getUint16(28, true);
    const stream = file.slice(start, start + compressedSize).stream();
    if (method === 0) return stream;
    if (method === 8) return stream.pipeThrough(new DecompressionStream("deflate-raw"));
    throw new Error(`${name} in ${file.name} is compressed in a way the app can't read. Unzip it and import the files inside instead.`);
}
