/**
 * Proxies public catalog share pages and app-link association files to the MovieApp API.
 * Static marketing/legal pages continue to be served from the ASSETS binding.
 *
 * Public member profiles (/u/<handle>) are proxied too; the API decides if one exists.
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
// Public member profile (opt-in): /u/<handle> and its link-preview image /u/<handle>/og.png.
// Handles are letters, digits and underscore only, so anything else never reaches the API.
const PROFILE_PATH_PATTERN = /^\/u\/[A-Za-z0-9_]{1,64}(?:\/og\.png)?$/;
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

export function isProfilePath(pathname) {
  return PROFILE_PATH_PATTERN.test(pathname);
}

const PUBLIC_WEB_PATHS = new Set(["/", "/movies", "/tv", "/daily"]);

// The web "movie of the day" game talks to its API on the same origin, so the page and its API share one
// proxy. Only these exact routes are forwarded, and only with the headers listed below.
const DAILY_API_PATH_PATTERN = /^\/api\/public\/daily-guess(\/(guess|skip|search))?$/;
const DAILY_API_MAX_BODY_BYTES = 1024;

export function isDailyApiPath(pathname) {
  return DAILY_API_PATH_PATTERN.test(pathname);
}

export function shouldProxyToApi(pathname) {
  return (
    PUBLIC_WEB_PATHS.has(pathname) ||
    isCatalogPath(pathname) ||
    isWatchlistPath(pathname) ||
    isDailyApiPath(pathname) ||
    isWatchRoomPath(pathname) ||
    isProfilePath(pathname) ||
    WELL_KNOWN_PATHS.has(pathname)
  );
}

export function canProxyPublicMethod(method) {
  return method === "GET" || method === "HEAD";
}

export function canProxyDailyApiMethod(method) {
  return method === "GET" || method === "HEAD" || method === "POST";
}

export function buildDailyApiProxyHeaders(requestHeaders) {
  const headers = buildProxyHeaders(requestHeaders);
  const player = requestHeaders.get("X-Daily-Player");
  if (player) {
    headers.set("X-Daily-Player", player);
  }

  const contentType = requestHeaders.get("Content-Type");
  if (contentType) {
    headers.set("Content-Type", contentType);
  }

  return headers;
}

export function isDailyApiBodyTooLarge(requestHeaders) {
  const length = Number(requestHeaders.get("Content-Length") ?? "0");
  return !Number.isFinite(length) || length > DAILY_API_MAX_BODY_BYTES;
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
      (isCatalogPath(pathname) || isWatchlistPath(pathname) || isWatchRoomPath(pathname) || isProfilePath(pathname))
    ) {
      const canonicalUrl = `${canonicalOrigin}${pathname}${url.search}`;
      return Response.redirect(canonicalUrl, 302);
    }

    const apiOrigin = env.CATALOG_SHARE_API_ORIGIN?.trim();
    if (isDailyApiPath(pathname) && apiOrigin) {
      if (!canProxyDailyApiMethod(request.method)) {
        return new Response("Method Not Allowed", { status: 405, headers: { Allow: "GET, HEAD, POST" } });
      }

      const hasBody = request.method === "POST";
      if (hasBody && isDailyApiBodyTooLarge(request.headers)) {
        return new Response("Payload Too Large", { status: 413 });
      }

      const target = new URL(`${pathname}${url.search}`, apiOrigin.replace(/\/$/, ""));
      return fetch(new Request(target.toString(), {
        method: request.method,
        headers: buildDailyApiProxyHeaders(request.headers),
        body: hasBody ? request.body : undefined,
        redirect: "manual",
      }));
    }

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
      const upstream = await fetch(proxied);
      if (isProfilePath(pathname)) {
        // Whatever the API answers (404 when the member never opted in or switched it off, 5xx
        // when it is down), a profile URL must never be indexed.
        const guarded = new Response(upstream.body, upstream);
        guarded.headers.set("X-Robots-Tag", "noindex, nofollow");
        return guarded;
      }

      return upstream;
    }

    return env.ASSETS.fetch(request);
  },
};
