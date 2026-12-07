import assert from "node:assert/strict";
import { test } from "node:test";
import {
  buildDailyApiProxyHeaders,
  buildInvitePageProxyHeaders,
  buildProxyHeaders,
  canProxyDailyApiMethod,
  canProxyPublicMethod,
  isCatalogPath,
  isDailyApiBodyTooLarge,
  isDailyApiPath,
  isInvitePath,
  isProfilePath,
  isWatchlistPath,
  normalizePublicPath,
  shouldProxyToApi,
} from "../src/worker.mjs";

function shouldRedirectOpenHostToCanonical(hostname, pathname) {
  const normalized = normalizePublicPath(pathname);
  return hostname === "open.moviecaveapp.com" && (isCatalogPath(normalized) || isWatchlistPath(normalized) || isProfilePath(normalized));
}

function buildCanonicalRedirect(pathname, search = "") {
  return `https://moviecaveapp.com${normalizePublicPath(pathname)}${search}`;
}

test("open subdomain catalog path redirects to canonical without loop", () => {
  const pathname = "/movie/3fa85f64-5717-4562-b3fc-2c963f66afa6";
  assert.equal(shouldRedirectOpenHostToCanonical("open.moviecaveapp.com", pathname), true);
  const target = buildCanonicalRedirect(pathname);
  assert.equal(target.startsWith("https://moviecaveapp.com/movie/"), true);
  assert.equal(shouldRedirectOpenHostToCanonical("moviecaveapp.com", pathname), false);
});

test("open subdomain watchlist path redirects to canonical", () => {
  const pathname = "/watchlist/abc123token";
  assert.equal(shouldRedirectOpenHostToCanonical("open.moviecaveapp.com", pathname), true);
  assert.equal(buildCanonicalRedirect(pathname), "https://moviecaveapp.com/watchlist/abc123token");
});

test("canonical host does not redirect to open", () => {
  const pathname = "/movie/3fa85f64-5717-4562-b3fc-2c963f66afa6";
  assert.equal(shouldRedirectOpenHostToCanonical("moviecaveapp.com", pathname), false);
});

test("public landing paths proxy to API when configured", () => {
  assert.equal(shouldProxyToApi("/"), true);
  assert.equal(shouldProxyToApi("/movies"), true);
  assert.equal(shouldProxyToApi("/tv"), true);
  assert.equal(shouldProxyToApi(normalizePublicPath("/movies/")), true);
  assert.equal(shouldProxyToApi("/watchlist/abc123token"), true);
  assert.equal(shouldProxyToApi("/delete-account"), false);
});

test("sitemap.xml is proxied to the API; robots.txt stays a static asset", () => {
  assert.equal(shouldProxyToApi("/sitemap.xml"), true);
  assert.equal(shouldProxyToApi("/sitemap.xml.gz"), false);
  assert.equal(shouldProxyToApi("/robots.txt"), false);
});

test("catalog proxy ignores extra path segments and forwards only safe headers", () => {
  const id = "3fa85f64-5717-4562-b3fc-2c963f66afa6";
  assert.equal(shouldProxyToApi(`/movie/${id}`), true);
  assert.equal(shouldProxyToApi(normalizePublicPath(`/tv/${id}/`)), true);
  assert.equal(shouldProxyToApi(`/movie/${id}/extra`), false);
  assert.equal(shouldProxyToApi(`/watchlist/${id}/extra`), false);
  assert.equal(canProxyPublicMethod("GET"), true);
  assert.equal(canProxyPublicMethod("POST"), false);

  const headers = buildProxyHeaders(new Headers({
    "Accept-Language": "tr-TR,tr;q=0.9",
    Accept: "text/html",
    Cookie: "session=secret",
    Authorization: "Bearer secret",
  }));
  assert.equal(headers.get("Accept-Language"), "tr-TR,tr;q=0.9");
  assert.equal(headers.get("Accept"), "text/html");
  assert.equal(headers.get("Cookie"), null);
  assert.equal(headers.get("Authorization"), null);
});

test("daily game page and its API proxy to the API, nothing else under /api does", () => {
  assert.equal(shouldProxyToApi("/daily"), true);
  assert.equal(shouldProxyToApi(normalizePublicPath("/daily/")), true);
  for (const path of [
    "/api/public/daily-guess",
    "/api/public/daily-guess/guess",
    "/api/public/daily-guess/skip",
    "/api/public/daily-guess/search",
  ]) {
    assert.equal(isDailyApiPath(path), true, path);
    assert.equal(shouldProxyToApi(path), true, path);
  }

  for (const path of [
    "/api/public/daily-guess/other",
    "/api/public/daily-guess/guess/extra",
    "/api/public/daily-guessing",
    "/api/auth/login",
    "/api/movies/search",
  ]) {
    assert.equal(isDailyApiPath(path), false, path);
    assert.equal(shouldProxyToApi(path), false, path);
  }
});

test("daily API allows POST, the page itself stays read-only", () => {
  assert.equal(canProxyDailyApiMethod("GET"), true);
  assert.equal(canProxyDailyApiMethod("POST"), true);
  assert.equal(canProxyDailyApiMethod("PUT"), false);
  assert.equal(canProxyDailyApiMethod("DELETE"), false);
  assert.equal(canProxyPublicMethod("POST"), false);
});

test("daily API proxy forwards only the player key and content type", () => {
  const headers = buildDailyApiProxyHeaders(new Headers({
    "X-Daily-Player": "player-key-0123456789",
    "Content-Type": "application/json",
    "Accept-Language": "tr",
    Cookie: "session=secret",
    Authorization: "Bearer secret",
    "X-Forwarded-For": "6.6.6.6",
  }));
  assert.equal(headers.get("X-Daily-Player"), "player-key-0123456789");
  assert.equal(headers.get("Content-Type"), "application/json");
  assert.equal(headers.get("Accept-Language"), "tr");
  assert.equal(headers.get("Cookie"), null);
  assert.equal(headers.get("Authorization"), null);
  assert.equal(headers.get("X-Forwarded-For"), null);
});

test("daily API proxy refuses oversized bodies", () => {
  assert.equal(isDailyApiBodyTooLarge(new Headers({ "Content-Length": "80" })), false);
  assert.equal(isDailyApiBodyTooLarge(new Headers()), false);
  assert.equal(isDailyApiBodyTooLarge(new Headers({ "Content-Length": "5000" })), true);
  assert.equal(isDailyApiBodyTooLarge(new Headers({ "Content-Length": "abc" })), true);
});

/** Mirrors wrangler.toml assets.run_worker_first = ["/"] */
const RUN_WORKER_FIRST_PATHS = ["/"];

function invokesWorkerBeforeAssets(pathname) {
  return RUN_WORKER_FIRST_PATHS.includes(pathname);
}

function resolveCanonicalHostRouting(pathname, apiOrigin) {
  const normalized = normalizePublicPath(pathname);
  if (shouldProxyToApi(normalized) && apiOrigin) {
    return { action: "proxy", target: `${apiOrigin.replace(/\/$/, "")}${normalized}` };
  }

  return { action: "assets" };
}

test("root / proxies to API even when dist/index.html exists (run_worker_first)", () => {
  const apiOrigin = "https://movieapp-fpkg.onrender.com";
  assert.equal(invokesWorkerBeforeAssets("/"), true);
  const routing = resolveCanonicalHostRouting("/", apiOrigin);
  assert.equal(routing.action, "proxy");
  assert.equal(routing.target, "https://movieapp-fpkg.onrender.com/");
});

test("static legal pages still use ASSETS (no API proxy)", () => {
  const apiOrigin = "https://movieapp-fpkg.onrender.com";
  for (const pathname of ["/privacy", "/terms", "/delete-account", "/auth/verify-email"]) {
    assert.equal(shouldProxyToApi(pathname), false);
    assert.equal(invokesWorkerBeforeAssets(pathname), false);
    assert.equal(resolveCanonicalHostRouting(pathname, apiOrigin).action, "assets");
  }
});

test("public profile paths proxy to the API and redirect from the open host", () => {
  assert.equal(isProfilePath("/u/ayse_d"), true);
  assert.equal(isProfilePath("/u/ayse_d/og.png"), true);
  assert.equal(shouldProxyToApi("/u/ayse_d"), true);
  assert.equal(shouldProxyToApi(normalizePublicPath("/u/ayse_d/")), true);
  assert.equal(shouldProxyToApi("/u/ayse_d/og.png"), true);
  // Anything that is not a plain handle never reaches the API.
  assert.equal(shouldProxyToApi("/u/"), false);
  assert.equal(shouldProxyToApi("/u/has.dot"), false);
  assert.equal(shouldProxyToApi("/u/a/b"), false);
  assert.equal(shouldProxyToApi("/u/ayse_d/other.png"), false);
  assert.equal(shouldProxyToApi("/u/" + "a".repeat(65)), false);
  assert.equal(shouldRedirectOpenHostToCanonical("open.moviecaveapp.com", "/u/ayse_d"), true);
  assert.equal(shouldRedirectOpenHostToCanonical("moviecaveapp.com", "/u/ayse_d"), false);
});

test("invite landing page proxies to the API and only invite pages see the User-Agent", () => {
  assert.equal(isInvitePath("/join/ABCD2345"), true);
  assert.equal(shouldProxyToApi("/join/ABCD2345"), true);
  assert.equal(shouldProxyToApi("/join/ABCD-2345"), true);
  assert.equal(shouldProxyToApi("/join/ABC"), false);
  assert.equal(shouldProxyToApi("/join/ABCD2345/extra"), false);
  assert.equal(shouldProxyToApi("/join"), false);

  const source = new Headers({ "User-Agent": "WhatsApp/2.23", Cookie: "session=secret", Accept: "text/html" });
  assert.equal(buildInvitePageProxyHeaders(source).get("User-Agent"), "WhatsApp/2.23");
  assert.equal(buildInvitePageProxyHeaders(source).get("Cookie"), null);
  assert.equal(buildProxyHeaders(source).get("User-Agent"), null);
});

test("readable catalog paths proxy to the API and redirect from the open host like GUID paths", () => {
  const readable = "/movie/interstellar-2014-6fU1YuoUIEWjx3pS0r2Lqg";
  assert.equal(isCatalogPath(readable), true);
  assert.equal(shouldProxyToApi(readable), true);
  assert.equal(shouldProxyToApi(normalizePublicPath("/tv/breaking-bad-2008-6fU1YuoUIEWjx3pS0r2Lqg/")), true);
  assert.equal(shouldProxyToApi(`${readable}/extra`), false);
  assert.equal(shouldRedirectOpenHostToCanonical("open.moviecaveapp.com", readable), true);
  assert.equal(shouldRedirectOpenHostToCanonical("moviecaveapp.com", readable), false);
  assert.equal(buildCanonicalRedirect(readable, "?a=1"), `https://moviecaveapp.com${readable}?a=1`);
});
