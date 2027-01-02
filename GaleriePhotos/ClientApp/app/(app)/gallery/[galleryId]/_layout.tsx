import { Drawer } from "expo-router/drawer";
import { DirectoriesStoreProvider } from "@/stores/directories";
import {
  useGlobalSearchParams,
  useLocalSearchParams,
  usePathname,
} from "expo-router";
import { MembersStoreProvider, useMembersStore } from "@/stores/members";
import { MeStoreProvider } from "@/stores/me";
import { DirectoryVisibilitiesStoreProvider } from "@/stores/directory-visibilities";
import { ActivityIndicator, Platform, useWindowDimensions } from "react-native";
import { UsersStoreProvider } from "@/stores/users";
import { PhotosStoreProvider } from "@/stores/photos";
import { observer } from "mobx-react-lite";
import BreadCrumbs from "@/components/bread-crumbs";
import { DirectoryStoreProvider, useDirectoryStore } from "@/stores/directory";
import { FaceNameStoreProvider, useFaceNameStore } from "@/stores/face-name";
import { FaceNamesStoreProvider } from "@/stores/face-names";
import {
  FaceNamesListStoreProvider,
  useFaceNamesListStore,
} from "@/stores/face-names-list";
import { PlacesStoreProvider } from "@/stores/places";
import { PlaceStoreProvider, usePlaceStore } from "@/stores/place";
import Icon from "@/components/Icon";
import { GalleryStoreProvider, useGalleryStore } from "@/stores/gallery";
import { SearchStoreProvider, useSearchStore } from "@/stores/search";
import DashboardHeader from "@/components/dashboard/DashboardHeader";
import { SelectedPhotosStoreProvider } from "@/stores/selected-photos";
import HeaderMenu from "@/components/header-menu";
import { FavoritesStoreProvider, useFavoritesStore } from "@/stores/favorites";
import { CollectionsListStoreProvider } from "@/stores/collections-list";

const GalleryLayoutContent = observer(function LayoutContent() {
  const membersStore = useMembersStore();
  const { permissionsPending, administrator } = membersStore;
  const { width } = useWindowDimensions();
  const isLargeScreen = width >= 768 && Platform.OS === "web";

  const placeStore = usePlaceStore();
  const faceNameStore = useFaceNameStore();
  const faceNamesListStore = useFaceNamesListStore();
  const directoryStore = useDirectoryStore();
  const galleryStore = useGalleryStore();
  const searchStore = useSearchStore();
  const favoritesStore = useFavoritesStore();

  return (
    <Drawer
      backBehavior={Platform.OS === "web" ? "history" : undefined}
      screenLayout={({ route, children }) => {
        if (route.name === "dashboard" && permissionsPending)
          return <ActivityIndicator style={{ flex: 1 }} />;
        return <>{children}</>;
      }}
      screenOptions={{
        drawerType: isLargeScreen ? "permanent" : undefined,
        drawerStyle: {
          width: 280,
        },
        // Sur grand écran, masquer le bouton hamburger car le drawer est permanent
        headerLeft: isLargeScreen ? () => null : undefined,
      }}
    >
      <Drawer.Screen
        name="index"
        options={{
          title: "Accueil",
          headerTitle: () => <BreadCrumbs store={galleryStore} />,
          headerRight: () => <HeaderMenu store={galleryStore} />,
          drawerIcon: ({ color, size }) => (
            <Icon set="mci" name="home" color={color} size={size} />
          ),
        }}
      />
      <Drawer.Screen
        name="photos/[photoId]"
        options={{
          title: "Photo",
          headerShown: false,
          drawerItemStyle: { display: "none" },
        }}
      />
      <Drawer.Screen
        name="tagging-recent"
        options={{
          title: "Dernières photos traitées",
          drawerItemStyle: { display: "none" },
        }}
      />
      <Drawer.Screen
        name="directory/index"
        options={{
          title: "Albums",
          headerTitle: () => <BreadCrumbs store={directoryStore} />,
          headerRight: () => <HeaderMenu store={directoryStore} />,
          drawerIcon: ({ color, size }) => (
            <Icon
              set="mci"
              name="folder-multiple-image"
              color={color}
              size={size}
            />
          ),
        }}
      />
      <Drawer.Screen
        name="directory/[directoryId]/photos/[photoId]"
        options={{
          title: "Photo",
          headerShown: false,
          drawerItemStyle: { display: "none" },
        }}
      />
      <Drawer.Screen
        name="directory/[directoryId]/index"
        options={{
          title: "Album",
          headerTitle: () => <BreadCrumbs store={directoryStore} />,
          headerRight: () => <HeaderMenu store={directoryStore} />,
          drawerItemStyle: { display: "none" },
        }}
      />

      <Drawer.Screen
        name="places/index"
        options={{
          title: "Lieux",
          headerTitle: () => <BreadCrumbs store={placeStore} />,
          headerRight: () => <HeaderMenu store={placeStore} />,
          drawerIcon: ({ color, size }) => (
            <Icon set="ion" name="map" color={color} size={size} />
          ),
        }}
      />
      <Drawer.Screen
        name="places/[placeId]/photos/[photoId]"
        options={{
          title: "Photo",
          headerShown: false,
          drawerItemStyle: { display: "none" },
        }}
      />
      <Drawer.Screen
        name="places/[placeId]/index"
        options={{
          title: "Album",
          headerTitle: () => <BreadCrumbs store={placeStore} />,
          headerRight: () => <HeaderMenu store={placeStore} />,
          drawerItemStyle: { display: "none" },
        }}
      />
      <Drawer.Screen
        name="face-names/index"
        options={{
          title: "Visages",
          headerTitle: () => <BreadCrumbs store={faceNamesListStore} />,
          headerRight: () => <HeaderMenu store={faceNamesListStore} />,
          drawerIcon: ({ color, size }) => (
            <Icon set="mci" name="face-recognition" color={color} size={size} />
          ),
        }}
      />
      <Drawer.Screen
        name="favorites/index"
        options={{
          title: "Favoris",
          headerTitle: () => <BreadCrumbs store={favoritesStore} />,
          headerRight: () => <HeaderMenu store={favoritesStore} />,
          drawerIcon: ({ color, size }) => (
            <Icon set="mci" name="star-outline" color={color} size={size} />
          ),
        }}
      />
      <Drawer.Screen
        name="face-names/[faceNameId]/photos/[photoId]"
        options={{
          title: "Photo",
          headerShown: false,
          drawerItemStyle: { display: "none" },
        }}
      />
      <Drawer.Screen
        name="face-names/[faceNameId]/index"
        options={{
          title: "Album",
          headerTitle: () => <BreadCrumbs store={faceNameStore} />,
          headerRight: () => <HeaderMenu store={faceNameStore} />,
          drawerItemStyle: { display: "none" },
        }}
      />
      <Drawer.Protected guard={permissionsPending || administrator}>
        <Drawer.Screen
          name="dashboard"
          options={{
            title: "Tableau de bord",
            drawerItemStyle: permissionsPending ? { display: "none" } : undefined,
            headerTitle: () => <DashboardHeader title="Tableau de bord" />,
            drawerIcon: ({ color, size }) => (
              <Icon set="mci" name="view-dashboard" color={color} size={size} />
            ),
          }}
        />
        <Drawer.Screen
          name="settings"
          options={{
            title: "Paramètres",
            drawerItemStyle: permissionsPending ? { display: "none" } : undefined,
            headerShown: false,
            drawerIcon: ({ color, size }) => (
              <Icon set="mci" name="cog" color={color} size={size} />
            ),
          }}
        />
      </Drawer.Protected>
      <Drawer.Screen
        name="search/index"
        options={{
          title: "Recherche",
          drawerItemStyle: { display: "none" },
          headerTitle: () => <BreadCrumbs store={searchStore} />,
          headerRight: () => <HeaderMenu store={searchStore} />,
          drawerIcon: ({ color, size }) => (
            <Icon set="mci" name="magnify" color={color} size={size} />
          ),
        }}
      />
      <Drawer.Screen
        name="search/photos/[photoId]"
        options={{
          title: "Photo",
          drawerItemStyle: { display: "none" },
          headerShown: false,
        }}
      />
      <Drawer.Screen
        name="slideshow"
        options={{
          title: "Diaporama",
          drawerItemStyle: { display: "none" },
          headerShown: false,
        }}
      />
      <Drawer.Screen
        name="directory/[directoryId]/slideshow"
        options={{
          title: "Diaporama",
          drawerItemStyle: { display: "none" },
          headerShown: false,
        }}
      />
      <Drawer.Screen
        name="face-names/[faceNameId]/slideshow"
        options={{
          title: "Diaporama",
          drawerItemStyle: { display: "none" },
          headerShown: false,
        }}
      />
      <Drawer.Screen
        name="places/[placeId]/slideshow"
        options={{
          title: "Diaporama",
          drawerItemStyle: { display: "none" },
          headerShown: false,
        }}
      />
      <Drawer.Screen
        name="search/slideshow"
        options={{
          title: "Diaporama",
          drawerItemStyle: { display: "none" },
          headerShown: false,
        }}
      />
      <Drawer.Screen
        name="favorites/slideshow"
        options={{
          title: "Diaporama",
          drawerItemStyle: { display: "none" },
          headerShown: false,
        }}
      />
      <Drawer.Screen
        name="favorites/photos/[photoId]"
        options={{
          title: "Photo",
          headerShown: false,
          drawerItemStyle: { display: "none" },
        }}
      />
      <Drawer.Screen
        name="collections/index"
        options={{
          title: "Collections",
          drawerIcon: ({ color, size }) => (
            <Icon set="mci" name="folder-heart" color={color} size={size} />
          ),
        }}
      />
      <Drawer.Screen
        name="collections/[collectionId]/index"
        options={{
          title: "Collection",
          drawerItemStyle: { display: "none" },
        }}
      />
      <Drawer.Screen
        name="collections/[collectionId]/photos/[photoId]"
        options={{
          title: "Photo",
          headerShown: false,
          drawerItemStyle: { display: "none" },
        }}
      />
      <Drawer.Screen
        name="collections/[collectionId]/slideshow"
        options={{
          title: "Diaporama",
          drawerItemStyle: { display: "none" },
          headerShown: false,
        }}
      />
    </Drawer>
  );
});

export default function GalleryLayout() {
  const pathname = usePathname();
  const { directoryId, order, faceNameId, placeId, query } =
    useGlobalSearchParams<{
      directoryId?: string;
      faceNameId?: string;
      placeId?: string;
      order: "date-asc" | "date-desc";
      query?: string;
    }>();
  const { galleryId } = useLocalSearchParams<{ galleryId?: string }>();
  const galleryIdNumber = Number(galleryId);
  const parseOptionalId = (value?: string) => {
    if (!value) return undefined;
    const parsed = Number(value);
    return Number.isSafeInteger(parsed) && parsed > 0 ? parsed : undefined;
  };

  if (!Number.isSafeInteger(galleryIdNumber) || galleryIdNumber <= 0) {
    return <ActivityIndicator style={{ flex: 1 }} />;
  }

  return (
    <MeStoreProvider>
      <UsersStoreProvider>
        <PhotosStoreProvider galleryId={galleryIdNumber}>
          <DirectoriesStoreProvider galleryId={galleryIdNumber}>
            <DirectoryVisibilitiesStoreProvider galleryId={galleryIdNumber}>
              <FaceNamesStoreProvider galleryId={galleryIdNumber}>
                <FaceNamesListStoreProvider>
                  <PlacesStoreProvider galleryId={galleryIdNumber}>
                    <MembersStoreProvider>
                      <SelectedPhotosStoreProvider>
                        <GalleryStoreProvider
                          galleryId={galleryIdNumber}
                          order={order}
                        >
                          <DirectoryStoreProvider
                            directoryId={
                              directoryId === "index"
                                ? directoryId
                                : parseOptionalId(directoryId)
                            }
                            order={order}
                          >
                            <FaceNameStoreProvider
                              faceNameId={parseOptionalId(faceNameId)}
                              order={order}
                            >
                              <PlaceStoreProvider
                                placeId={parseOptionalId(placeId)}
                                loadCountries={pathname.endsWith("/places")}
                                order={order}
                              >
                                <SearchStoreProvider
                                  galleryId={galleryIdNumber}
                                  query={query}
                                  order={order}
                                >
                                  <FavoritesStoreProvider
                                    order={order}
                                    galleryId={galleryIdNumber}
                                  >
                                    <CollectionsListStoreProvider
                                      galleryId={galleryIdNumber}
                                    >
                                      <GalleryLayoutContent />
                                    </CollectionsListStoreProvider>
                                  </FavoritesStoreProvider>
                                </SearchStoreProvider>
                              </PlaceStoreProvider>
                            </FaceNameStoreProvider>
                          </DirectoryStoreProvider>
                        </GalleryStoreProvider>
                      </SelectedPhotosStoreProvider>
                    </MembersStoreProvider>
                  </PlacesStoreProvider>
                </FaceNamesListStoreProvider>
              </FaceNamesStoreProvider>
            </DirectoryVisibilitiesStoreProvider>
          </DirectoriesStoreProvider>
        </PhotosStoreProvider>
      </UsersStoreProvider>
    </MeStoreProvider>
  );
}
