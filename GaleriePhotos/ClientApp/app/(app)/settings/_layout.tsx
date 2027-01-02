import { UsersStoreProvider } from "@/stores/users";
import { useMeStore } from "@/stores/me";
import Drawer from "expo-router/drawer";
import { observer } from "mobx-react-lite";
import React from "react";
import { ActivityIndicator, Platform, useWindowDimensions } from "react-native";
import Icon from "@/components/Icon";

export default observer(function SettingsLayout() {
  const { loading, administrator } = useMeStore();
  const { width } = useWindowDimensions();
  const isLargeScreen = Platform.OS === "web" && width >= 768;

  return (
    <UsersStoreProvider>
      <Drawer
        screenOptions={{
          drawerType: isLargeScreen ? "permanent" : undefined,
          drawerStyle: { width: 280 },
          headerLeft: isLargeScreen ? () => null : undefined,
        }}
        screenLayout={({ children }) => {
          if (loading) return <ActivityIndicator style={{ flex: 1 }} />;
          return <>{administrator ? children : null}</>;
        }}
      >
        <Drawer.Screen
          name="index"
          options={{
            title: "Utilisateurs",
            drawerIcon: ({ color, size }) => (
              <Icon
                set="mci"
                name="account-multiple"
                color={color}
                size={size}
              />
            ),
          }}
        />
        <Drawer.Screen
          name="galleries"
          options={{
            title: "Galeries",
            drawerIcon: ({ color, size }) => (
              <Icon set="mci" name="image-multiple" color={color} size={size} />
            ),
          }}
        />
        <Drawer.Screen
          name="background-services"
          options={{
            title: "Services",
            drawerIcon: ({ color, size }) => (
              <Icon set="mci" name="server" color={color} size={size} />
            ),
          }}
        />
      </Drawer>
    </UsersStoreProvider>
  );
});
