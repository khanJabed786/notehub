const adUnits = document.querySelectorAll(".adsbygoogle[data-ad-client][data-ad-slot]");

if (adUnits.length > 0) {
    window.adsbygoogle = window.adsbygoogle || [];
    for (const unit of adUnits) {
        window.adsbygoogle.push({});
    }

    const adScript = document.createElement("script");
    adScript.async = true;
    adScript.crossOrigin = "anonymous";
    adScript.src = `https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js?client=${encodeURIComponent(adUnits[0].dataset.adClient)}`;
    document.head.appendChild(adScript);
}
