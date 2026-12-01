import * as pdfjsLib from "/pdfjs/pdf.min.mjs";

pdfjsLib.GlobalWorkerOptions.workerSrc = "/pdfjs/pdf.worker.min.mjs";

const shell = document.querySelector("#reader-shell");
const stack = document.querySelector("#pdf-canvas-stack");
const thumbnailList = document.querySelector("#thumbnail-list");
const pageNumber = document.querySelector("#page-number");
const pageCount = document.querySelector("#page-count");
const textSearch = document.querySelector("#text-search");
const zoomLevel = document.querySelector("#zoom-level");
const readerStatus = document.querySelector("#reader-status");
let pdfDocument = null;
let currentPage = 1;
let scale = 1;

const watermark = document.querySelector("#reader-watermark");
watermark.textContent = shell.dataset.watermark;

const loadingTask = pdfjsLib.getDocument({ url: shell.dataset.file });
try {
    pdfDocument = await loadingTask.promise;
    readerStatus.hidden = true;
} catch (error) {
    readerStatus.textContent = "This PDF could not be opened. Please try again later or contact NoteHub support.";
    readerStatus.classList.add("reader-status-error");
    console.error("PDF reader failed to load the document.", error);
    throw error;
}
pageCount.textContent = `of ${pdfDocument.numPages}`;
pageNumber.max = pdfDocument.numPages;

async function renderPage(number, targetScale = scale) {
    const page = await pdfDocument.getPage(number);
    const container = stack.querySelector(`[data-page="${number}"]`);
    if (!container) return;
    const viewport = page.getViewport({ scale: targetScale });
    let canvas = container.querySelector("canvas");
    if (!canvas) {
        canvas = document.createElement("canvas");
        container.appendChild(canvas);
    }
    const context = canvas.getContext("2d");
    canvas.height = viewport.height;
    canvas.width = viewport.width;
    container.style.height = `${viewport.height}px`;
    container.style.width = `${viewport.width}px`;
    await page.render({ canvasContext: context, viewport }).promise;
}

async function buildPages() {
    stack.replaceChildren();
    thumbnailList.replaceChildren();
    for (let number = 1; number <= pdfDocument.numPages; number++) {
        const pageContainer = document.createElement("div");
        pageContainer.className = "pdf-page";
        pageContainer.dataset.page = number;
        const pageWatermark = document.createElement("div");
        pageWatermark.className = "pdf-page-watermark";
        pageWatermark.textContent = shell.dataset.watermark;
        pageWatermark.setAttribute("aria-hidden", "true");
        pageContainer.appendChild(pageWatermark);
        stack.appendChild(pageContainer);

        const thumbnail = document.createElement("button");
        thumbnail.type = "button";
        thumbnail.className = "pdf-thumbnail";
        thumbnail.textContent = number;
        thumbnail.addEventListener("click", () => {
            currentPage = number;
            pageNumber.value = number;
            pageContainer.scrollIntoView({ behavior: "smooth", block: "start" });
        });
        thumbnailList.appendChild(thumbnail);
    }
    await Promise.all(Array.from(stack.children).map((container, index) => renderPage(index + 1)));
}

async function changePage(delta) {
    currentPage = Math.max(1, Math.min(pdfDocument.numPages, currentPage + delta));
    pageNumber.value = currentPage;
    stack.querySelector(`[data-page="${currentPage}"]`)?.scrollIntoView({ behavior: "smooth", block: "start" });
}

document.querySelector("#previous-page").addEventListener("click", () => changePage(-1));
document.querySelector("#next-page").addEventListener("click", () => changePage(1));
pageNumber.addEventListener("change", () => {
    currentPage = Math.max(1, Math.min(pdfDocument.numPages, Number(pageNumber.value) || 1));
    pageNumber.value = currentPage;
    stack.querySelector(`[data-page="${currentPage}"]`)?.scrollIntoView({ behavior: "smooth", block: "start" });
});
document.querySelector("#zoom-in").addEventListener("click", async () => {
    scale = Math.min(2.5, scale + 0.25);
    zoomLevel.value = String(scale);
    try {
        await buildPages();
        readerStatus.hidden = true;
    } catch (error) {
        readerStatus.textContent = "The PDF loaded, but one or more pages could not be rendered.";
        readerStatus.classList.add("reader-status-error");
        console.error("PDF reader failed to render document pages.", error);
    }
});
document.querySelector("#zoom-out").addEventListener("click", async () => {
    scale = Math.max(0.5, scale - 0.25);
    zoomLevel.value = String(scale);
    await buildPages();
});
zoomLevel.addEventListener("change", async () => {
    scale = Number(zoomLevel.value);
    await buildPages();
});
document.querySelector("#fit-width").addEventListener("click", async () => {
    const page = await pdfDocument.getPage(currentPage);
    const availableWidth = document.querySelector("#reader-document").clientWidth - 80;
    scale = availableWidth / page.getViewport({ scale: 1 }).width;
    await buildPages();
});
document.querySelector("#fit-page").addEventListener("click", async () => {
    const page = await pdfDocument.getPage(currentPage);
    const availableHeight = window.innerHeight - 150;
    scale = availableHeight / page.getViewport({ scale: 1 }).height;
    await buildPages();
});
document.querySelector("#fullscreen").addEventListener("click", () => {
    if (!document.fullscreenElement) shell.requestFullscreen?.();
    else document.exitFullscreen?.();
});

textSearch.addEventListener("keydown", async event => {
    if (event.key !== "Enter") return;
    const term = textSearch.value.trim().toLowerCase();
    if (!term) return;
    for (let number = 1; number <= pdfDocument.numPages; number++) {
        const page = await pdfDocument.getPage(number);
        const text = await page.getTextContent();
        const found = text.items.some(item => item.str?.toLowerCase().includes(term));
        if (found) {
            currentPage = number;
            pageNumber.value = number;
            stack.querySelector(`[data-page="${number}"]`)?.scrollIntoView({ behavior: "smooth", block: "start" });
            break;
        }
    }
});

shell.addEventListener("contextmenu", event => event.preventDefault());
shell.addEventListener("keydown", event => {
    if ((event.ctrlKey || event.metaKey) && ["c", "p", "s", "u"].includes(event.key.toLowerCase())) {
        event.preventDefault();
    }
});
shell.addEventListener("copy", event => event.preventDefault());
document.addEventListener("dragstart", event => event.preventDefault());

await buildPages();
