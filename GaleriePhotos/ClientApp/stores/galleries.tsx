import { action, makeObservable, observable, observableRef } from "mobx";
import { Gallery, GalleryFull } from "../services/views";
import { MeController } from "../services/me";
import { createContext, use, useMemo } from "react";
import { useApiClient } from "folke-service-helpers";
import { MapLoader } from "./map-loader";
import { GalleryController } from "@/services/gallery";

class GalleriesStore {
  memberships: Gallery[] | null = null;
  loading = false;
  constructor(
    private meService: MeController,
    private galleryLoader: MapLoader<GalleryFull, [number]>,
    private galleryService: GalleryController
  ) {
    makeObservable(this, {
      memberships: observableRef,
      loading: observable,
      setResult: action,
      load: action,
      setLoading: action,
    });
  }

  get(id: number) {
    if (!Number.isSafeInteger(id) || id <= 0) return null;
    return this.galleryLoader.getValue(id);
  }

  setLoading(loading: boolean) {
    this.loading = loading;
  }

  async load() {
    if (this.loading || this.memberships) return;
    this.setLoading(true);
    try {
      const result = await this.meService.getMyGalleries();
      if (result.ok) this.setResult(result.value);
      else this.setResult([]);
    } catch (error) {
      console.error("GalleriesStore: Error loading galleries:", error);
      this.setResult([]);
    } finally {
      this.setLoading(false);
    }
  }

  setResult(memberships: Gallery[]) {
    this.memberships = memberships;
  }

  loadPhotos(
    galleryId: number,
    sortOrder: string,
    offset: number,
    count: number,
    startDate?: string | null
  ) {
    return this.galleryService.getPhotos(galleryId, sortOrder, offset, count, startDate);
  }
}

const GalleriesStoreContext = createContext<GalleriesStore | null>(null);

export function GalleriesStoreProvider({
  children,
}: {
  children: React.ReactNode;
}) {
  const apiClient = useApiClient();
  const store = useMemo(() => {
    const meController = new MeController(apiClient);
    const galleryController = new GalleryController(apiClient);
    const galleryLoader = new MapLoader<GalleryFull, [number]>(
      galleryController.getById
    );
    return new GalleriesStore(meController, galleryLoader, galleryController);
  }, [apiClient]);
  return (
    <GalleriesStoreContext value={store}>
      {children}
    </GalleriesStoreContext>
  );
}

export function useGalleriesStore() {
  const store = use(GalleriesStoreContext);
  if (!store) throw new Error("No GalleriesStoreContext provided");

  return store;
}
