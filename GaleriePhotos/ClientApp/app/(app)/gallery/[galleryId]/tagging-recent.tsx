import { useApiClient } from "folke-service-helpers";
import { useLocalSearchParams } from "expo-router";
import { useCallback, useEffect, useState } from "react";
import { ActivityIndicator, Image, Pressable, ScrollView, StyleSheet, Text, View } from "react-native";
import { Link } from "expo-router";
import { usePhotosStore } from "@/stores/photos";

type RecentPhoto = {
  id: number;
  publicId: string;
  name: string;
  processedAtUtc: string;
};

export default function TaggingRecentPhotosScreen() {
  const { galleryId } = useLocalSearchParams<{ galleryId: string }>();
  const apiClient = useApiClient();
  const photosStore = usePhotosStore();
  const [photos, setPhotos] = useState<RecentPhoto[] | null>(null);
  const [failed, setFailed] = useState(false);

  const load = useCallback(async () => {
    setFailed(false);
    try {
      const result = await apiClient.fetchJson<RecentPhoto[]>(
        `api/tagging/admin/${galleryId}/recent`, "GET", undefined,
      );
      if (result.ok) setPhotos(result.value);
      else setFailed(true);
    } catch {
      setFailed(true);
    }
  }, [apiClient, galleryId]);

  useEffect(() => { void load(); }, [load]);

  if (!photos && !failed) {
    return <View style={styles.centered}><ActivityIndicator /><Text>Chargement…</Text></View>;
  }
  if (failed) {
    return <View style={styles.centered}><Text>Impossible de charger les photos traitées.</Text></View>;
  }

  return (
    <ScrollView contentContainerStyle={styles.container}>
      <Text style={styles.title}>Dernières photos traitées</Text>
      {photos?.length === 0 && <Text>Aucune photo traitée pour le moment.</Text>}
      <View style={styles.grid}>
        {photos?.map((photo) => (
          <Link
            key={photo.id}
            href={{
              pathname: "/gallery/[galleryId]/photos/[photoId]",
              params: { galleryId: String(galleryId), photoId: String(photo.id) },
            }}
            asChild
          >
            <Pressable style={styles.photo} accessibilityLabel={photo.name}>
              <Image source={{ uri: photosStore.getThumbnail(photo.publicId) }} style={styles.thumbnail} />
              <Text numberOfLines={1} style={styles.name}>{photo.name}</Text>
              <Text style={styles.date}>{new Date(photo.processedAtUtc).toLocaleString()}</Text>
            </Pressable>
          </Link>
        ))}
      </View>
    </ScrollView>
  );
}

const styles = StyleSheet.create({
  centered: { flex: 1, alignItems: "center", justifyContent: "center", gap: 12 },
  container: { padding: 20, gap: 16 },
  title: { fontSize: 22, fontWeight: "600" },
  grid: { flexDirection: "row", flexWrap: "wrap", gap: 12 },
  photo: { width: 180, gap: 4 },
  thumbnail: { width: 180, height: 135, borderRadius: 4, backgroundColor: "#eee" },
  name: { fontSize: 14 },
  date: { color: "#666", fontSize: 12 },
});
