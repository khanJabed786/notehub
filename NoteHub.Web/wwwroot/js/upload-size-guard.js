(() => {
    const maxUploadBytes = 4 * 1024 * 1024;
    const formatSize = bytes => `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
    const dialog = document.createElement("dialog");

    dialog.className = "upload-limit-dialog";
    dialog.setAttribute("aria-labelledby", "upload-limit-title");
    dialog.innerHTML = `
        <div class="upload-limit-dialog__content">
            <p class="eyebrow">File size limit</p>
            <h2 id="upload-limit-title">This upload is too large</h2>
            <p data-upload-limit-message></p>
            <ul data-upload-limit-files></ul>
            <p class="upload-limit-dialog__hint">Compress the files or select fewer/smaller files so the combined size is 4 MB or less.</p>
            <div class="upload-limit-dialog__actions">
                <button type="button" class="upload-limit-dialog__clear" data-upload-limit-clear>Clear files and choose smaller ones</button>
                <button type="button" class="upload-limit-dialog__close" data-upload-limit-close>Keep editing</button>
            </div>
        </div>`;
    document.body.append(dialog);

    let activeForm = null;

    const getSelectedFiles = form => Array.from(form.querySelectorAll('input[type="file"]'))
        .flatMap(input => Array.from(input.files || []).map(file => ({ input, file })));

    const showLimitDialog = (form, selectedFiles) => {
        activeForm = form;
        const totalBytes = selectedFiles.reduce((total, item) => total + item.file.size, 0);
        const message = dialog.querySelector("[data-upload-limit-message]");
        const fileList = dialog.querySelector("[data-upload-limit-files]");
        const oversizedFiles = selectedFiles.filter(item => item.file.size > maxUploadBytes);

        message.textContent = `Your selected files total ${formatSize(totalBytes)}. NoteHub allows up to 4 MB combined per upload to stay safely within Vercel's request-size limit.`;
        fileList.replaceChildren();
        selectedFiles.forEach(({ file }) => {
            const item = document.createElement("li");
            item.textContent = `${file.name} - ${formatSize(file.size)}${file.size > maxUploadBytes ? " (over the per-file limit)" : ""}`;
            fileList.append(item);
        });
        fileList.hidden = selectedFiles.length === 0;
        dialog.querySelector("[data-upload-limit-clear]").textContent =
            oversizedFiles.length > 0 ? "Clear files and choose smaller ones" : "Clear files and select fewer";

        if (typeof dialog.showModal === "function") {
            if (!dialog.open) {
                dialog.showModal();
            }
        } else {
            window.alert(`${message.textContent}\n\nCompress the files or select fewer/smaller files, then try again.`);
            activeForm = null;
        }
    };

    document.querySelectorAll('form[enctype="multipart/form-data"]').forEach(form => {
        const fileInputs = Array.from(form.querySelectorAll('input[type="file"]'));
        if (fileInputs.length === 0) {
            return;
        }

        const checkFiles = () => {
            const selectedFiles = getSelectedFiles(form);
            const totalBytes = selectedFiles.reduce((total, item) => total + item.file.size, 0);
            if (selectedFiles.length > 0 &&
                (totalBytes > maxUploadBytes || selectedFiles.some(item => item.file.size > maxUploadBytes))) {
                showLimitDialog(form, selectedFiles);
                return false;
            }
            return true;
        };

        fileInputs.forEach(input => input.addEventListener("change", checkFiles));
        form.addEventListener("submit", event => {
            if (!checkFiles()) {
                event.preventDefault();
            }
        });
    });

    dialog.querySelector("[data-upload-limit-clear]").addEventListener("click", () => {
        if (!activeForm) {
            return;
        }
        const firstFileInput = activeForm.querySelector('input[type="file"]');
        activeForm.querySelectorAll('input[type="file"]').forEach(input => {
            input.value = "";
        });
        dialog.close();
        if (firstFileInput) {
            firstFileInput.focus();
        }
    });

    dialog.querySelector("[data-upload-limit-close]").addEventListener("click", () => dialog.close());
    dialog.addEventListener("close", () => {
        activeForm = null;
    });
})();
