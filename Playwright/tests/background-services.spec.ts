import { expect, test } from "@playwright/test";
import { registerApiMocks } from "./helpers/apiMocks.ts";

const settingsPath = "/settings/background-services";
const administrator = { id: "admin-1", name: "Admin", administrator: true };

function createDeferred() {
  let resolve!: () => void;
  const promise = new Promise<void>((complete) => {
    resolve = complete;
  });
  return { promise, resolve };
}

test("keeps background services open when an administrator reloads the page", async ({
  page,
}) => {
  await page.setViewportSize({ width: 1280, height: 800 });
  await registerApiMocks(page, { galleryId: 1, user: administrator });
  let profile = createDeferred();
  await page.route("**/api/me/me", async (route) => {
    await profile.promise;
    await route.fulfill({ json: administrator });
  });
  await page.route("**/api/background-services/states", (route) =>
    route.fulfill({ json: { galleryScanByGallery: [] } }),
  );
  await page.route("**/api/background-services/tagging-agent", (route) =>
    route.fulfill({ json: { enabled: false, connected: false, lastSeenUtc: null } }),
  );
  await page.route("**/api/background-services/tagging-progress", (route) =>
    route.fulfill({ json: [
      { galleryId: 2, galleryName: "Galerie test", backfillEnabled: true, processed: 3, remaining: 25, failed: 1 },
      { galleryId: 3, galleryName: "Seafile", backfillEnabled: false, processed: 14, remaining: 0, failed: 0 },
    ] }),
  );

  for (const navigate of [() => page.goto(settingsPath), () => page.reload()]) {
    profile = createDeferred();
    const profileRequest = page.waitForRequest("**/api/me/me");
    try {
      await navigate();
      await profileRequest;
      await expect(page.getByRole("progressbar")).toBeVisible();
      await expect(page).toHaveURL(new RegExp(`${settingsPath}$`));
    } finally {
      profile.resolve();
    }
    await expect(page.getByText("Agent de tagging")).toBeVisible();
    await expect(page.getByText("Galerie test", { exact: true })).toBeVisible();
    await expect(page.getByText("Photos traitées : 3", { exact: true })).toBeVisible();
    await expect(page.getByText("Photos restantes : 25", { exact: true })).toBeVisible();
    await expect(page.getByText("Dont 1 en échec", { exact: true })).toBeVisible();
    await expect(page.getByText("Seafile", { exact: true })).toBeVisible();
    await expect(page.getByText("Photos restantes : 0", { exact: true })).toBeVisible();
    await expect(
      page.getByRole("button", { name: /Utilisateurs$/ }),
    ).toBeInViewport();
    await expect(page).toHaveURL(new RegExp(`${settingsPath}$`));
  }

  await page.setViewportSize({ width: 390, height: 800 });
  await page.reload();
  await expect(page.getByText("Agent de tagging")).toBeVisible();
  await expect(
    page.getByRole("button", { name: /Utilisateurs$/ }),
  ).not.toBeInViewport();
});

test("redirects users without administrator rights away from background services", async ({
  page,
}) => {
  await registerApiMocks(page, {
    galleryId: 1,
    user: { ...administrator, administrator: false },
  });
  await page.goto(settingsPath);
  await expect(page).toHaveURL(/\/gallery\/choose$/);
  await expect(page.getByText("Agent de tagging")).not.toBeVisible();
});
