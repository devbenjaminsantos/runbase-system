import { expect, test } from "@playwright/test";

test("reports the frontend deployment commit", async ({ request }) => {
  const response = await request.get("/health");

  expect(response.ok()).toBe(true);
  expect(response.headers()["cache-control"]).toContain("no-store");
  expect(await response.json()).toEqual({
    status: "Healthy",
    commit: process.env.VERCEL_GIT_COMMIT_SHA ?? null
  });
});
