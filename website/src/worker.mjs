/**
 * Proxies public catalog share pages and app-link association files to the MovieApp API.
 * Static marketing/legal pages continue to be served from the ASSETS binding.
 *
 * open.moviecaveapp.com catalog paths redirect to canonical moviecaveapp.com (no duplicate HTML).
 */
const CATALOG_PATH_PATTERN = /^\/(movie|tv)\/([^/?#]+)$/;
const WATCHLIST_PATH_PATTERN = /^\/watchlist\/([^/?#]+)$/;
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

    if (host === appOpenHost && (isCatalogPath(pathname) || isWatchlistPath(pathname))) {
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
