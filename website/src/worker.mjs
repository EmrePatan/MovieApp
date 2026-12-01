/**
 * Proxies public catalog share pages and app-link association files to the MovieApp API.
 * Static marketing/legal pages continue to be served from the ASSETS binding.
 *
 * open.moviecaveapp.com catalog paths redirect to canonical moviecaveapp.com (no duplicate HTML).
 */
const CATALOG_PATH_PATTERN = /^\/(movie|tv)\/([^/?#]+)$/;
const WATCHLIST_PATH_PATTERN = /^\/watchlist\/([^/?#]+)$/;
const WATCH_ROOM_PATH_PATTERN = /^\/watch\/([^/?#]+)$/;
// Same token format as the API. Only these shapes are ever forwarded with a body.
const WATCH_API_PATH_PATTERN = /^\/watch-api\/([A-Za-z0-9_-]{32,128})(?:\/(join|leave|votes|providers))?$/;
const WATCH_API_POST_ACTIONS = new Set(["join", "leave", "votes"]);
const WATCH_API_MAX_BODY_BYTES = 4096;
const WATCH_API_REQUEST_HEADERS = ["Accept", "Accept-Language", "Content-Type", "X-Watch-Participant"];
const WELL_KNOWN_PATHS = new Set([
  "/.well-known/apple-app-site-association",
  "/.well-known/assetlinks.json",
]);

function resolveCanonicalOrigin(env) {
  const configured = env.CATALOG_SHARE_CANONICAL_ORIGIN?.trim();
  if (configured) {
    return configured.replace(/\/$/, "");
  }

  return "https://moviecaveapp.com";
}

function resolveAppOpenHost(env) {
  const configured = env.CATALOG_SHARE_APP_OPEN_HOST?.trim();
  if (configured) {
    return configured.toLowerCase();
  }

  return "open.moviecaveapp.com";
}

export function normalizePublicPath(pathname) {
  if (pathname.length > 1 && pathname.endsWith("/")) {
    return pathname.replace(/\/+$/, "");
  }

  return pathname;
}

export function isCatalogPath(pathname) {
  return CATALOG_PATH_PATTERN.test(pathname);
}

export function isWatchlistPath(pathname) {
  return WATCHLIST_PATH_PATTERN.test(pathname);
}

export function isWatchRoomPath(pathname) {
  return WATCH_ROOM_PATH_PATTERN.test(pathname);
}

/** The only write surface of the site: the web voting page of a watch room. */
export function resolveWatchApiRequest(pathname) {
  const match = pathname.match(WATCH_API_PATH_PATTERN);
  if (!match) {
    return null;
  }

  const [, token, action] = match;
  return {
    apiPath: `/api/public/watch-rooms/${token}${action ? `/${action}` : ""}`,
    method: action && WATCH_API_POST_ACTIONS.has(action) ? "POST" : "GET",
  };
}

async function proxyWatchApi(request, watchApi, apiOrigin) {
  if (request.method !== watchApi.method) {
    return new Response("Method Not Allowed", { status: 405, headers: { Allow: watchApi.method } });
  }

  const headers = new Headers();
  for (const name of WATCH_API_REQUEST_HEADERS) {
    const value = request.headers.get(name);
    if (value) {
      headers.set(name, value);
    }
  }

  let body;
  if (watchApi.method === "POST") {
    // The declared length stops large uploads early; the real length is what counts.
    if (Number(request.headers.get("Content-Length") ?? 0) > WATCH_API_MAX_BODY_BYTES) {
      return new Response("Payload Too Large", { status: 413 });
    }

    body = await request.arrayBuffer();
    if (body.byteLength > WATCH_API_MAX_BODY_BYTES) {
      return new Response("Payload Too Large", { status: 413 });
    }
  }

  const target = new URL(watchApi.apiPath, apiOrigin.replace(/\/$/, ""));
  return fetch(new Request(target.toString(), { method: watchApi.method, headers, body, redirect: "manual" }));
}

const PUBLIC_WEB_PATHS = new Set(["/", "/movies", "/tv"]);

export function shouldProxyToApi(pathname) {
  return (
    PUBLIC_WEB_PATHS.has(pathname) ||
    isCatalogPath(pathname) ||
    isWatchlistPath(pathname) ||
    isWatchRoomPath(pathname) ||
    WELL_KNOWN_PATHS.has(pathname)
  );
}

export function canProxyPublicMethod(method) {
  return method === "GET" || method === "HEAD";
}

export function buildProxyHeaders(requestHeaders) {
  const headers = new Headers();
  const acceptLanguage = requestHeaders.get("Accept-Language");
  if (acceptLanguage) {
    headers.set("Accept-Language", acceptLanguage);
  }

  const accept = requestHeaders.get("Accept");
  if (accept) {
    headers.set("Accept", accept);
  }

  return headers;
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const pathname = normalizePublicPath(url.pathname);
    const host = url.hostname.toLowerCase();
    const appOpenHost = resolveAppOpenHost(env);
    const canonicalOrigin = resolveCanonicalOrigin(env);

    if (
      host === appOpenHost &&
      (isCatalogPath(pathname) || isWatchlistPath(pathname) || isWatchRoomPath(pathname))
    ) {
      const canonicalUrl = `${canonicalOrigin}${pathname}${url.search}`;
      return Response.redirect(canonicalUrl, 302);
    }

    const apiOrigin = env.CATALOG_SHARE_API_ORIGIN?.trim();
    const watchApi = resolveWatchApiRequest(pathname);
    if (watchApi && apiOrigin) {
      return proxyWatchApi(request, watchApi, apiOrigin);
    }

    if (shouldProxyToApi(pathname) && apiOrigin) {
      if (!canProxyPublicMethod(request.method)) {
        return new Response("Method Not Allowed", { status: 405, headers: { Allow: "GET, HEAD" } });
      }

      const target = new URL(`${pathname}${url.search}`, apiOrigin.replace(/\/$/, ""));
      const proxied = new Request(target.toString(), {
        method: request.method,
        headers: buildProxyHeaders(request.headers),
        redirect: "manual",
      });
      return fetch(proxied);
    }

    return env.ASSETS.fetch(request);
  },
};
