export async function onRequest({ request, env }) {
    if (!env.NOTEHUB_ORIGIN || !env.NOTEHUB_EDGE_KEY) {
        return new Response("NoteHub proxy is not configured.", { status: 503 });
    }

    const incomingUrl = new URL(request.url);
    let originUrl;
    try {
        originUrl = new URL(env.NOTEHUB_ORIGIN);
    } catch {
        return new Response("NoteHub origin URL is invalid.", { status: 500 });
    }

    if (originUrl.protocol !== "https:" || originUrl.pathname !== "/") {
        return new Response("NoteHub origin must be an HTTPS origin URL.", { status: 500 });
    }

    originUrl.pathname = incomingUrl.pathname;
    originUrl.search = incomingUrl.search;

    const upstreamRequest = new Request(originUrl, request);
    const headers = new Headers(upstreamRequest.headers);
    for (const header of [
        "connection",
        "content-length",
        "host",
        "keep-alive",
        "proxy-authenticate",
        "proxy-authorization",
        "te",
        "trailer",
        "transfer-encoding",
        "upgrade"
    ]) {
        headers.delete(header);
    }

    headers.set("X-NoteHub-Edge-Key", env.NOTEHUB_EDGE_KEY);
    headers.set("X-Forwarded-Host", incomingUrl.host);
    headers.set("X-Forwarded-Proto", incomingUrl.protocol.slice(0, -1));

    const clientIp = request.headers.get("CF-Connecting-IP");
    if (clientIp) {
        headers.set("X-Forwarded-For", clientIp);
    } else {
        headers.delete("X-Forwarded-For");
    }

    return fetch(new Request(upstreamRequest, {
        headers,
        redirect: "manual"
    }));
}
