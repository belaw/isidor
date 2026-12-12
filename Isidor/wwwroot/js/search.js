// The Find bar: searches the text of every comment and reply like the browser's Ctrl+F, hides the
// threads without a result and marks the results. Marking uses the CSS Custom Highlight API, which
// leaves the page's elements alone, so Blazor's picture of them stays right.

const canMark = typeof Highlight === "function" && "highlights" in CSS;
const resultMarks = canMark ? new Highlight() : null;
const currentMark = canMark ? new Highlight() : null;
if (canMark) {
    currentMark.priority = 1;
    CSS.highlights.set("find-result", resultMarks);
    CSS.highlights.set("find-current", currentMark);
}

// Threads in page order, { element, first, end } over `comments`, which holds each comment's
// folded text and the text nodes it came from. Threads are only ever added at the end while a
// video loads, so the index grows with them; reset() starts over when the page shows other comments.
let threads = [];
let comments = [];

// Results as parallel lists of comment index and offset; the query's length gives their end.
// searchedThreads threads were searched for searchedQuery.
let searchedQuery = "";
let searchedThreads = 0;
let queryLength = 0;
let resultComment = [];
let resultStart = [];
let current = -1;

// Results are marked only in threads near the visible part of the list, so a search with
// hundreds of thousands of results stays quick.
const threadResults = new Map(); // thread element -> [first result, end]
const markedRanges = new Map();  // thread element -> its marked ranges
let observer = null;
let observedList = null;

function getList() {
    return document.querySelector(".comment-list");
}

// Lowercase without changing the length, so offsets in the folded text match the original.
function fold(text) {
    const lower = text.toLowerCase();
    if (lower.length === text.length) return lower;
    let result = "";
    for (const char of text) {
        const folded = char.toLowerCase();
        result += folded.length === char.length ? folded : char;
    }
    return result;
}

function indexComment(element) {
    const walker = document.createTreeWalker(element, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT);
    const segments = [];
    let text = "";
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
        if (node.nodeType === Node.TEXT_NODE) {
            segments.push({ node, start: text.length });
            text += node.data;
        } else if (node.nodeName === "BR") {
            text += "\n"; // so a result can't run from one line into the next
        }
    }
    return { text: fold(text), segments };
}

// Indexes threads added since the last call. Returns false if the page shows other comments and
// the index started over.
function updateIndex(list) {
    const elements = list.querySelectorAll(".thread");
    const same = elements.length >= threads.length && (threads.length === 0 || elements[0] === threads[0].element);
    if (!same) reset();
    for (let i = threads.length; i < elements.length; i++) {
        const first = comments.length;
        for (const text of elements[i].querySelectorAll(".comment-text")) comments.push(indexComment(text));
        threads.push({ element: elements[i], first, end: comments.length });
    }
    return same;
}

// Where an offset in a comment's text falls among its text nodes; an end offset belongs to the node it ends.
function locate(comment, offset, isEnd) {
    const { segments } = comment;
    for (let i = segments.length - 1; i >= 0; i--) {
        const { node, start } = segments[i];
        if (isEnd ? start < offset : start <= offset) return { node, offset: Math.min(offset - start, node.data.length) };
    }
    return { node: segments[0].node, offset: 0 };
}

function createRange(result) {
    const comment = comments[resultComment[result]];
    const start = locate(comment, resultStart[result], false);
    const end = locate(comment, resultStart[result] + queryLength, true);
    const range = new Range();
    range.setStart(start.node, start.offset);
    range.setEnd(end.node, end.offset);
    return range;
}

function markThread(element, visible) {
    const marked = markedRanges.get(element);
    if (!visible) {
        if (marked) for (const range of marked) resultMarks.delete(range);
        markedRanges.delete(element);
        return;
    }
    const results = threadResults.get(element);
    if (marked || !results) return;
    const ranges = [];
    for (let result = results[0]; result < results[1]; result++) {
        const range = createRange(result);
        ranges.push(range);
        resultMarks.add(range);
    }
    markedRanges.set(element, ranges);
}

function clearMarks() {
    observer?.disconnect();
    threadResults.clear();
    markedRanges.clear();
    resultMarks?.clear();
    currentMark?.clear();
}

function getObserver(list) {
    if (observer && observedList === list) return observer;
    observer?.disconnect();
    observedList = list;
    observer = new IntersectionObserver(entries => {
        for (const entry of entries) markThread(entry.target, entry.isIntersecting);
    }, { root: list, rootMargin: "1000px 0px" });
    return observer;
}

// Scrolls the list so the range is in the middle, unless it's already in view. Rectangles are in
// screen pixels of the zoomed page (app.js), scrollTop in the list's own CSS pixels.
function scrollToRange(list, range) {
    const box = list.getBoundingClientRect();
    const rect = range.getBoundingClientRect();
    if (rect.top >= box.top && rect.bottom <= box.bottom) return;
    const zoom = list.currentCSSZoom ?? 1;
    list.scrollTop += Math.round((rect.top - box.top - (box.height - rect.height) / 2) / zoom);
}

function showCurrent(scroll) {
    currentMark?.clear();
    if (current < 0) return;
    const range = createRange(current);
    currentMark?.add(range);
    const list = getList();
    if (scroll && list) scrollToRange(list, range);
}

/**
 * Searches the comments for the text, hides the threads without a result and returns the number
 * of results. Goes to the first result, or with keepCurrent (the same search again, after more
 * comments loaded) only searches the new threads and stays on the current result without scrolling.
 */
export function find(text, keepCurrent) {
    const list = getList();
    if (!list) {
        reset();
        return 0;
    }

    const query = fold(text);
    const sameComments = updateIndex(list);
    const start = keepCurrent && sameComments && query === searchedQuery ? searchedThreads : 0;
    if (start === 0) {
        clearMarks();
        resultComment = [];
        resultStart = [];
    }

    searchedQuery = query;
    searchedThreads = threads.length;
    queryLength = query.length;
    const watch = canMark && query ? getObserver(list) : null;
    for (let t = start; t < threads.length; t++) {
        const thread = threads[t];
        const first = resultComment.length;
        if (query) {
            for (let c = thread.first; c < thread.end; c++) {
                const commentText = comments[c].text;
                for (let at = commentText.indexOf(query); at >= 0; at = commentText.indexOf(query, at + query.length)) {
                    resultComment.push(c);
                    resultStart.push(at);
                }
            }
        }

        const found = resultComment.length > first;
        thread.element.classList.toggle("find-hidden", query !== "" && !found);
        if (!found) continue;
        threadResults.set(thread.element, [first, resultComment.length]);
        const replies = thread.element.querySelector(":scope > .replies");
        if (replies) replies.open = true;
        watch?.observe(thread.element);
    }

    const count = resultComment.length;
    current = count === 0 ? -1 : keepCurrent ? Math.min(Math.max(current, 0), count - 1) : 0;
    showCurrent(!keepCurrent);
    return count;
}

/** The current result, counted from 0, or -1 if there is none. */
export function getCurrent() {
    return current;
}

/** Goes to the next (1) or previous (-1) result, wrapping around, and returns it. */
export function move(delta) {
    const count = resultComment.length;
    if (count === 0) return -1;
    current = ((current + delta) % count + count) % count;
    showCurrent(true);
    return current;
}

/** Forgets the comments on the page, for when it shows other ones, and shows every thread again. */
export function reset() {
    clearMarks();
    getList()?.querySelectorAll(".find-hidden").forEach(element => element.classList.remove("find-hidden"));
    threads = [];
    comments = [];
    resultComment = [];
    resultStart = [];
    searchedQuery = "";
    searchedThreads = 0;
    queryLength = 0;
    current = -1;
}
