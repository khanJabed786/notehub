const checkoutButton = document.querySelector("#razorpay-button");

if (checkoutButton) {
    checkoutButton.addEventListener("click", () => {
        if (!window.Razorpay) {
            window.alert("Payment checkout could not load. Please try again later.");
            return;
        }

        const options = {
            key: checkoutButton.dataset.key,
            amount: checkoutButton.dataset.amount,
            currency: checkoutButton.dataset.currency,
            name: "NoteHub",
            description: checkoutButton.dataset.description,
            order_id: checkoutButton.dataset.orderId,
            handler: response => {
                const form = document.createElement("form");
                form.method = "post";
                form.action = "/payment/verify";
                const fields = {
                    purchaseId: checkoutButton.dataset.purchaseId,
                    razorpayOrderId: response.razorpay_order_id,
                    razorpayPaymentId: response.razorpay_payment_id,
                    razorpaySignature: response.razorpay_signature
                };
                for (const [name, value] of Object.entries(fields)) {
                    const input = document.createElement("input");
                    input.type = "hidden";
                    input.name = name;
                    input.value = value;
                    form.appendChild(input);
                }
                const token = document.querySelector('input[name="__RequestVerificationToken"]');
                if (token) {
                    form.appendChild(token.cloneNode());
                }
                document.body.appendChild(form);
                form.submit();
            }
        };
        new window.Razorpay(options).open();
    });
}
