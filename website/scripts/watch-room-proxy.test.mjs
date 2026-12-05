import assert from "node:assert/strict";
import { afterEach, test } from "node:test";
import worker, { resolveWatchApiRequest, shouldProxyToApi } from "../src/worker.mjs";

const token = "a".repeat(43);
const env = { CATALOG_SHARE_API_ORIGIN: "https://api.example.test" };
const realFetch = globalThis.fetch;

afterEach(() => {
  globalThis.fetch = realFetch;
});

function captureFetch() {
  const calls = [];
  globalThis.fetch = async (request) => {
    calls.push({
      url: request.url,
      method: request.method,
      headers: Object.fromEntries(request.headers),
      body: request.method === "POST" ? await request.text() : null,
    });
    return new Response("{}", { status: 200 });
  };
  return calls;
}

test("only the watch room API shapes resolve", () => {
  assert.deepEqual(resolveWatchApiRequest(`/watch-api/${token}`), {
    apiPath: `/api/public/watch-rooms/${token}`,
    method: "GET",
  });
  assert.equal(resolveWatchApiRequest(`/watch-api/${token}/votes`).method, "POST");
  assert.equal(resolveWatchApiRequest(`/watch-api/${token}/providers`).method, "GET");
  assert.equal(resolveWatchApiRequest(`/watch-api/${token}/start`), null);
  assert.equal(resolveWatchApiRequest(`/watch-api/${token}/votes/extra`), null);
  assert.equal(resolveWatchApiRequest("/watch-api/short"), null);
  assert.equal(resolveWatchApiRequest(`/watch-api/..%2F..%2Fauth%2Flogin${token}`), null);
  assert.equal(shouldProxyToApi(`/watch/${token}`), true);
});

test("a vote is forwarded with the allowed headers only", async () => {
  const calls = captureFetch();
  await worker.fetch(
    new Request(`https://moviecaveapp.com/watch-api/${token}/votes`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        "X-Watch-Participant": "k".repeat(43),
        Authorization: "Bearer secret",
        Cookie: "a=b",
      },
      body: '{"position":0,"liked":true}',
    }),
    env,
  );

  assert.equal(calls.length, 1);
  assert.equal(calls[0].url, `https://api.example.test/api/public/watch-rooms/${token}/votes`);
  assert.equal(calls[0].body, '{"position":0,"liked":true}');
  assert.equal(calls[0].headers["x-watch-participant"], "k".repeat(43));
  assert.equal(calls[0].headers.authorization, undefined);
  assert.equal(calls[0].headers.cookie, undefined);
});

test("wrong methods and large bodies never reach the API", async () => {
  const calls = captureFetch();
  const url = `https://moviecaveapp.com/watch-api/${token}/join`;

  const wrongMethod = await worker.fetch(new Request(url, { method: "DELETE" }), env);
  const tooLarge = await worker.fetch(
    new Request(url, { method: "POST", body: "x".repeat(4097) }),
    env,
  );
  const otherPost = await worker.fetch(
    new Request(`https://moviecaveapp.com/watch/${token}`, { method: "POST", body: "{}" }),
    env,
  );

  assert.equal(wrongMethod.status, 405);
  assert.equal(tooLarge.status, 413);
  assert.equal(otherPost.status, 405);
  assert.equal(calls.length, 0);
});
