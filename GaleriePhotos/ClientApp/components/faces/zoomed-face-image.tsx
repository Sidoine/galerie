import { Face } from "@/services/views";
import React, { useEffect, useMemo, useState } from "react";
import {
  View,
  Image,
  ActivityIndicator,
  StyleSheet,
  Text,
  ViewStyle,
  StyleProp,
  ImageStyle,
} from "react-native";
import { usePhotosStore } from "@/stores/photos";
import { observer } from "mobx-react-lite";

// Composant séparé pour gérer le zoom et l'encadrement du visage
export const ZoomedFaceImage = observer(function ZoomedFaceImage({
  face,
}: {
  face: Face;
}) {
  // Dimensions originales de l'image et conteneur pour calculer le zoom et le cadrage
  const [imageInfoState, setImageInfoState] = useState<{
    publicId: string;
    status: "loaded" | "failed";
    size: { width: number; height: number } | null;
  } | null>(null);
  const [containerSize, setContainerSize] = useState<number | null>(null);

  const photoStore = usePhotosStore();
  const photo = photoStore.imageLoader.getValue(face.photoId);
  const photoUrl = photo?.publicId ? photoStore.getImage(photo.publicId) : null;
  const imageInfo =
    photo?.publicId && imageInfoState?.publicId === photo.publicId
      ? imageInfoState
      : null;
  const imageSize = imageInfo?.size ?? null;
  const loading = Boolean(photoUrl && !imageInfo);

  useEffect(() => {
    if (!photo?.publicId || !photoUrl) return;
    let cancelled = false;
    const publicId = photo.publicId;
    // Récupère la taille originale pour calculer le zoom et le cadrage du visage.
    Image.getSize(
      photoUrl,
      (width, height) => {
        if (!cancelled) {
          setImageInfoState({
            publicId,
            status: "loaded",
            size: { width, height },
          });
        }
      },
      () => {
        if (!cancelled) {
          setImageInfoState({ publicId, status: "failed", size: null });
        }
      }
    );
    return () => {
      cancelled = true;
    };
  }, [photo?.publicId, photoUrl]);

  // Calcul des styles dynamiques
  const { imageStyle, boxStyle } = useMemo<{
    imageStyle: StyleProp<ImageStyle>;
    boxStyle: StyleProp<ViewStyle>;
  }>(() => {
    if (!imageSize || !containerSize) return { imageStyle: {}, boxStyle: {} };
    const { width: iw, height: ih } = imageSize;
    const ratio = iw / ih;
    let fittedW: number;
    let fittedH: number;
    if (ratio >= 1) {
      // image plus large
      fittedW = containerSize;
      fittedH = containerSize / ratio;
    } else {
      fittedH = containerSize;
      fittedW = containerSize * ratio;
    }
    const zoom = 1.5;
    const scale = (fittedH / ih) * zoom;
    const xPos = face.x + face.width / 2;
    const yPos = face.y + face.height / 2;
    // Calcul translations pour centrer le visage après scale
    const translateX = containerSize / 2 - xPos * scale;
    const translateY = containerSize / 2 - yPos * scale;
    const boxW = face.width * scale;
    const boxH = face.height * scale;
    const boxLeft = translateX + face.x * scale;
    const boxTop = translateY + face.y * scale;
    return {
      imageStyle: {
        width: fittedW * zoom,
        height: fittedH * zoom,
        transform: [{ translateX }, { translateY }],
      } as const,
      boxStyle: {
        position: "absolute" as const,
        left: boxLeft,
        top: boxTop,
        width: boxW,
        height: boxH,
        borderWidth: 2,
        borderColor: "#ffeb3b",
        borderRadius: 4,
        pointerEvents: "none",
      } as const,
    };
  }, [imageSize, containerSize, face.x, face.y, face.width, face.height]);

  const photoDateLabel = photo?.dateTime
    ? new Date(photo.dateTime).toLocaleDateString(undefined, {
        year: "numeric",
        month: "2-digit",
        day: "2-digit",
      })
    : undefined;

  return (
    <View
      style={styles.previewImageContainer}
      onLayout={(e) => setContainerSize(e.nativeEvent.layout.width)}
    >
      {loading && <ActivityIndicator size="small" />}
      {!loading && photoUrl && (
        <View style={styles.zoomContainer}>
          <Image
            source={{ uri: photoUrl }}
            style={[styles.previewImage, imageStyle]}
            resizeMode="contain"
          />
          {/* Rectangle englobant */}
          <View style={boxStyle} />
        </View>
      )}
      {photoDateLabel && (
        <View style={styles.photoDateBadge}>
          <Text style={styles.photoDateBadgeText}>{photoDateLabel}</Text>
        </View>
      )}
    </View>
  );
});

const styles = StyleSheet.create({
  previewImageContainer: {
    width: "100%",
    aspectRatio: 1,
    marginBottom: 12,
    justifyContent: "center",
    alignItems: "center",
    backgroundColor: "#000",
    borderRadius: 8,
    overflow: "hidden",
  },
  previewImage: {
    width: "100%",
    height: "100%",
  },
  zoomContainer: {
    position: "absolute",
    inset: 0,
    overflow: "hidden",
  },
  photoDateBadge: {
    position: "relative",
    left: 0,
    bottom: -130,
    backgroundColor: "rgba(0,0,0,0.55)",
    paddingHorizontal: 6,
    paddingVertical: 2,
    borderRadius: 8,
    pointerEvents: "none",
  },
  photoDateBadgeText: {
    color: "#fff",
    fontSize: 12,
    fontWeight: "600",
    letterSpacing: 0.5,
  },
});
