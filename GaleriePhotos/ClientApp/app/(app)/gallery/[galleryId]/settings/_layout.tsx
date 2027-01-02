import Drawer from "expo-router/drawer";
import Icon from "@/components/Icon";
import { useMembersStore } from "@/stores/members";
import { observer } from "mobx-react-lite";
import { ActivityIndicator } from "react-native";

export default observer(function GallerySettingsLayout() {
  const { permissionsPending, administrator } = useMembersStore();
  return (
    <Drawer
      screenLayout={({ children }) => {
        if (permissionsPending) return <ActivityIndicator style={{ flex: 1 }} />;
        return <>{administrator ? children : null}</>;
      }}
    >
      <Drawer.Screen
        name="index"
        options={{
          title: "Paramètres de la galerie",
          drawerIcon: ({ color, size }) => (
            <Icon set="mci" name="cog" color={color} size={size} />
          ),
        }}
      />
      <Drawer.Screen
        name="gallery-members"
        options={{
          title: "Membres",
          drawerIcon: ({ color, size }) => (
            <Icon set="mci" name="account-multiple" color={color} size={size} />
          ),
        }}
      />
      <Drawer.Screen
        name="directory-visibility-settings"
        options={{
          title: "Paramètres de visibilité",
          drawerIcon: ({ color, size }) => (
            <Icon set="mci" name="eye-settings" color={color} size={size} />
          ),
        }}
      />
      <Drawer.Screen
        name="back"
        options={{
          title: "Retour",
          drawerIcon: ({ color, size }) => (
            <Icon set="ion" name="arrow-back" color={color} size={size} />
          ),
        }}
      />
    </Drawer>
  );
});
