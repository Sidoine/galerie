import { useApiClient } from "folke-service-helpers";
import { MapLoader } from "./map-loader";
import { computed, action, makeObservable, observable, observableRef } from "mobx";
import { User, UserPatch, GalleryMember } from "../services/views";
import { UserController } from "../services/user";
import { createContext, use, useMemo } from "react";

export class UsersStore {
  memberships: GalleryMember[] | null = null;
  loadingMemberships = false;

  constructor(
    public usersLoader: MapLoader<User[], []>,
    private userService: UserController
  ) {
    makeObservable(this, {
      memberships: observableRef,
      loadingMemberships: observable,
      patch: action,
      users: computed,
    });
  }

  get users() {
    return this.usersLoader.getValue() || [];
  }

  patch(user: User, patch: UserPatch) {
    if (patch.administrator !== undefined) {
      user.administrator = patch.administrator;
    }

    this.userService.patch(user.id, patch);
  }
}

const UsersStoreContext = createContext<UsersStore | null>(null);

export function UsersStoreProvider({
  children,
}: {
  children: React.ReactNode;
}) {
  const apiClient = useApiClient();
  const store = useMemo(() => {
    const userService = new UserController(apiClient);
    return new UsersStore(
      new MapLoader(() => userService.getAll()),
      userService
    );
  }, [apiClient]);
  return (
    <UsersStoreContext value={store}>
      {children}
    </UsersStoreContext>
  );
}

export function useUsersStore() {
  const store = use(UsersStoreContext);
  if (!store) throw new Error("No UsersStoreContext provided");
  return store;
}
