import { expect, test } from "@playwright/test";
import { registerApiMocks } from "./helpers/apiMocks.ts";

function createDeferred() {
  let resolve!: () => void;
  const promise = new Promise<void>((complete) => {
    resolve = complete;
  });
  return { promise, resolve };
}

test("opens the selected gallery from the gallery chooser", async ({ page }) => {
  const firstGallery = { id: 1, name: "Première galerie", rootDirectoryId: 10, numberOfPhotos: 0, coverPhotoId: null };
  const selectedGallery = { id: 2, name: "Galerie choisie", rootDirectoryId: 20, numberOfPhotos: 0, coverPhotoId: null };
  await registerApiMocks(page, {
    galleryId: selectedGallery.id,
    user: { id: "member-1", name: "Membre", administrator: false },
    galleries: [firstGallery, selectedGallery],
    gallery: selectedGallery,
  });

  await page.goto("/gallery/choose");
  await page.getByText(selectedGallery.name, { exact: true }).click();
  await expect(page).toHaveURL(/\/gallery\/2(?:\?.*)?$/);
  await expect(page.getByRole("link", { name: selectedGallery.name })).toBeVisible();
});

test("ignores invalid optional gallery route parameters", async ({ page }) => {
  const gallery = { id: 2, name: "Galerie test", rootDirectoryId: 20, numberOfPhotos: 0, coverPhotoId: null };
  await registerApiMocks(page, {
    galleryId: gallery.id,
    user: { id: "member-1", name: "Membre", administrator: false },
    galleries: [gallery],
    gallery,
  });

  await page.goto("/gallery/2?placeId=NaN&directoryId=NaN&faceNameId=NaN");
  await expect(page.getByRole("link", { name: gallery.name })).toBeVisible();
});

test("keeps the selected gallery visible after a full page reload", async ({ page }) => {
  const gallery = { id: 2, name: "Galerie rechargée", rootDirectoryId: 20, numberOfPhotos: 0, coverPhotoId: null };
  await registerApiMocks(page, {
    galleryId: gallery.id,
    user: { id: "member-1", name: "Membre", administrator: false },
    galleries: [gallery],
    gallery,
  });
  const pageErrors: string[] = [];
  page.on("pageerror", (error) => pageErrors.push(error.message));

  await page.goto(`/gallery/${gallery.id}`);
  await expect(page.getByRole("link", { name: gallery.name })).toBeVisible();
  await page.reload();
  await expect(page.getByRole("link", { name: gallery.name })).toBeVisible();
  expect(pageErrors).toEqual([]);
});

test("opens global settings without a blank page", async ({ page }) => {
  const gallery = { id: 2, name: "Galerie paramètres", rootDirectoryId: 20, numberOfPhotos: 0, coverPhotoId: null };
  await registerApiMocks(page, {
    galleryId: gallery.id,
    user: { id: "admin-1", name: "Administrateur", administrator: true },
    galleries: [gallery],
    gallery,
  });
  const pageErrors: string[] = [];
  page.on("pageerror", (error) => pageErrors.push(error.message));

  await page.goto(`/gallery/${gallery.id}`);
  await page.getByRole("tab", { name: "Paramètres globaux" }).click();
  await expect(page).toHaveURL(/\/settings(?:\/)?$/);
  await expect(page.getByText("Utilisateurs", { exact: true }).first()).toBeVisible();
  expect(pageErrors).toEqual([]);
});

test("does not mount a protected gallery while authentication is loading", async ({ page }) => {
  const pageErrors: string[] = [];
  page.on("pageerror", (error) => pageErrors.push(error.message));

  await page.goto("/gallery/1");
  await page.waitForTimeout(100);

  expect(pageErrors).toEqual([]);
});

test("saves the automatic tagging setting for one gallery", async ({ page }) => {
  const galleryId = 2;
  const user = { id: "admin-1", name: "Admin", administrator: true };
  const gallery = {
    id: galleryId,
    name: "Galerie test",
    rootDirectoryId: 10,
    numberOfPhotos: 0,
    coverPhotoId: null,
  };
  const member = {
    id: 1, galleryId, galleryName: gallery.name, userId: user.id,
    userName: user.name, directoryVisibility: 1, isAdministrator: true,
  };
  let settings = {
    id: galleryId,
    name: gallery.name,
    rootDirectory: "F:/Sync/Mes photos",
    thumbnailsDirectory: "F:/Sync/Thumbnails",
    dataProvider: 0,
    seafileServerUrl: null,
    seafileApiKey: null,
    administratorNames: [user.name],
    taggingEnabled: false,
    taggingBackfillEnabled: false,
  };
  await registerApiMocks(page, {
    galleryId,
    user,
    galleries: [gallery],
    gallery,
    members: [member],
  });
  await page.route(`**/api/galleries/${galleryId}/settings`, (route) =>
    route.fulfill({ json: settings }),
  );
  await page.route(`**/api/galleries/${galleryId}`, async (route) => {
    if (route.request().method() !== "PATCH") return route.fallback();
    const update = route.request().postDataJSON();
    expect(update.taggingEnabled).toBe(true);
    expect(update.taggingBackfillEnabled).toBe(true);
    settings = {
      ...settings,
      taggingEnabled: update.taggingEnabled,
      taggingBackfillEnabled: update.taggingBackfillEnabled,
    };
    await route.fulfill({ json: settings });
  });

  await page.goto(`/gallery/${galleryId}`);
  await page.getByRole("button", { name: /Paramètres$/ }).click();
  const tagging = page.getByRole("switch", { name: "Tagging automatique" });
  const backfill = page.getByRole("switch", { name: "Rattrapage automatique" });
  await expect(tagging).not.toBeChecked();
  await expect(backfill).not.toBeChecked();
  await tagging.click();
  await backfill.click();
  await page.getByRole("button", { name: "Enregistrer" }).click();
  await expect(page.getByText("Galerie mise à jour avec succès")).toBeVisible();
  await expect(tagging).toBeChecked();
  await expect(backfill).toBeChecked();
  await expect(page.getByRole("button", { name: "Enregistrer" })).toBeDisabled();

  const permissions = createDeferred();
  await page.route(`**/api/galleries/${galleryId}/members`, async (route) => {
    await permissions.promise;
    await route.fulfill({ json: [member] });
  });
  const request = page.waitForRequest(`**/api/galleries/${galleryId}/members`);
  try {
    await page.reload();
    await request;
    await expect(page.getByRole("progressbar")).toBeVisible();
    await expect(page).toHaveURL(new RegExp(`/gallery/${galleryId}/settings$`));
    await expect(tagging).not.toBeVisible();
  } finally {
    permissions.resolve();
  }
  await expect(tagging).toBeChecked();
  await expect(backfill).toBeChecked();
  await expect(page).toHaveURL(new RegExp(`/gallery/${galleryId}/settings$`));
});

test("keeps gallery settings restricted to gallery administrators", async ({ page }) => {
  const galleryId = 2;
  const user = { id: "member-1", name: "Membre", administrator: false };
  const gallery = {
    id: galleryId,
    name: "Galerie test",
    rootDirectoryId: 10,
    numberOfPhotos: 0,
    coverPhotoId: null,
  };
  await registerApiMocks(page, {
    galleryId,
    user,
    galleries: [gallery],
    gallery,
    members: [{
      id: 1, galleryId, galleryName: gallery.name, userId: user.id,
      userName: user.name, directoryVisibility: 1, isAdministrator: false,
    }],
  });
  await page.goto(`/gallery/${galleryId}/settings`);
  await expect(page).toHaveURL(new RegExp(`/gallery/${galleryId}$`));
  await expect(page.getByRole("switch", { name: "Tagging automatique" })).not.toBeVisible();
});
