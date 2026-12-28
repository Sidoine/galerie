import { expect, test } from "@playwright/test";
import { registerApiMocks } from "./helpers/apiMocks.ts";

const galleryId = 1;

test("loads and displays auto-named face pairs on the dashboard", async ({
  page,
}) => {
  const pairRequests: string[] = [];
  page.on("request", (request) => {
    if (request.url().includes("/faces/auto-named-pairs")) {
      pairRequests.push(request.url());
    }
  });

  await registerApiMocks(page, {
    galleryId,
    user: { id: "admin", administrator: true },
    galleries: [{ id: galleryId, name: "Test Gallery", rootDirectoryId: 10 }],
    gallery: { id: galleryId, name: "Test Gallery", rootDirectoryId: 10 },
    members: [
      {
        id: 1,
        galleryId,
        galleryName: "Test Gallery",
        userId: "admin",
        userName: "Admin",
        directoryVisibility: 1,
        isAdministrator: true,
      },
    ],
    dashboardStatistics: {
      photosWithoutGpsCount: 0,
      albumsWithPhotosWithoutGpsCount: 0,
      albumsWithoutGps: [],
      autoNamedFacesCount: 1,
      autoNamedFaceSamples: [],
    },
    gpsBackfillProgress: {
      totalPhotosWithoutGps: 0,
      processedCount: 0,
      lastProcessedPhotoId: 0,
    },
    autoNamedFacePairs: [
      {
        faceId: 501,
        photoId: 101,
        referenceFaceId: 502,
        name: "Alice",
        x: 0,
        y: 0,
        width: 10,
        height: 10,
        namedAt: null,
      },
    ],
  });

  await page.goto(`/gallery/${galleryId}`);
  await page.getByRole("button", { name: /Tableau de bord/ }).click();
  await expect(page).toHaveURL(
    new RegExp(`/gallery/${galleryId}/dashboard$`)
  );

  await expect(page.getByText("Afficher les paires")).toBeVisible();
  await expect.poll(() => pairRequests.length).toBe(1);
  await page.getByText("Afficher les paires").click();

  await expect(page.getByText("1 paires affichées")).toBeVisible();
  await expect(page.getByText("Accepter", { exact: true })).toBeVisible();
});
