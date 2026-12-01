const pendingPayment = document.querySelector(".payment-pending");
const paymentCheckStatus = document.querySelector("#payment-check-status");

if (pendingPayment && paymentCheckStatus) {
    const purchaseId = pendingPayment.dataset.purchaseId;
    let attempts = 0;
    const maxAttempts = 20;

    const checkPayment = async () => {
        if (attempts >= maxAttempts) {
            paymentCheckStatus.textContent = "Payment is not confirmed yet. Do not pay again. This page can be refreshed later, or contact notehub365@gmail.com with your order details.";
            return;
        }
        attempts += 1;
        try {
            const response = await fetch(`/payment/check/${encodeURIComponent(purchaseId)}`, {
                cache: "no-store",
                credentials: "same-origin",
                headers: { Accept: "application/json" }
            });
            if (!response.ok) {
                throw new Error(`Payment status check failed with HTTP ${response.status}.`);
            }
            const result = await response.json();
            if (result.paid && result.redirectUrl) {
                paymentCheckStatus.textContent = "Payment confirmed. Opening your access…";
                window.location.assign(result.redirectUrl);
                return;
            }
            paymentCheckStatus.textContent = "Payment is processing. Checking again…";
            window.setTimeout(checkPayment, Math.max(2, result.retryAfterSeconds || 3) * 1000);
        } catch (error) {
            paymentCheckStatus.textContent = "Could not check the payment right now. Retrying…";
            console.error("Payment confirmation check failed.", error);
            window.setTimeout(checkPayment, 5000);
        }
    };

    window.setTimeout(checkPayment, 1500);
}
