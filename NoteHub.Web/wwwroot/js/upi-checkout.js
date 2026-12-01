const copyUpiButton = document.querySelector("#copy-upi-id");
const copyStatus = document.querySelector("#upi-copy-status");

if (copyUpiButton && copyStatus) {
    copyUpiButton.addEventListener("click", async () => {
        try {
            await navigator.clipboard.writeText(copyUpiButton.dataset.value || "");
            copyStatus.textContent = "UPI ID copied.";
        } catch (error) {
            copyStatus.textContent = "Copy was blocked by the browser. Select and copy the UPI ID shown above.";
            console.error("Could not copy the UPI ID.", error);
        }
    });
}
