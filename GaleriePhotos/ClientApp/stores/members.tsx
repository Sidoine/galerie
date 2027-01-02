import { useApiClient } from "folke-service-helpers";
import { action, computed, makeObservable, observable } from "mobx";
import { User, GalleryMember } from "../services/views";
import { createContext, use, useEffect, useMemo } from "react";
import { useDirectoriesStore } from "./directories";
import { GalleryMemberController } from "@/services/galleryMember";
import { MeStore, useMeStore } from "./me";
import { useAuthenticationStore } from "./authentication";

class MembersStore {
  members: GalleryMember[] = [];
  membersLoaded = false;

  constructor(
    private galleryMemberService: GalleryMemberController,
    public galleryId: number,
    private meStore: MeStore
  ) {
    makeObservable(this, {
      setMembershipAdmin: action,
      setMembershipVisibility: action,
      members: observable,
      membersLoaded: observable,
      setMembers: action,
      administrator: computed,
      permissionsPending: computed,
      member: computed,
    });
  }

  setMembers(members: GalleryMember[]) {
    this.members = members;
    this.membersLoaded = true;
  }

  async loadMembers() {
    try {
      const result = await this.galleryMemberService.getGalleryMembers(this.galleryId);
      this.setMembers(result.ok ? result.value : []);
    } catch {
      this.setMembers([]);
    }
  }

  get permissionsPending() {
    return this.meStore.loading || !this.membersLoaded;
  }

  get member() {
    return this.members.find((x) => x.userId === this.meStore.me?.id);
  }

  get administrator() {
    return this.member?.isAdministrator || false;
  }

  async setMembershipAdmin(membership: GalleryMember, isAdmin: boolean) {
    membership.isAdministrator = isAdmin;
    await this.galleryMemberService.updateUserGalleryMembership(
      membership.userId,
      membership.galleryId,
      { isAdministrator: isAdmin }
    );
  }

  async setMembershipVisibility(
    membership: GalleryMember,
    directoryVisibility: number
  ) {
    membership.directoryVisibility = directoryVisibility;
    await this.galleryMemberService.updateUserGalleryMembership(
      membership.userId,
      membership.galleryId,
      { directoryVisibility }
    );
  }

  async addMembership(
    user: User,
    visibility: number,
    isAdministrator: boolean
  ) {
    const created = await this.galleryMemberService.addUserToGallery(
      user.id,
      this.galleryId,
      {
        directoryVisibility: visibility,
        isAdministrator,
      }
    );
    if (created.ok) {
      await this.loadMembers();
    }
  }
}

const MembersStoreContext = createContext<MembersStore | null>(null);

export function MembersStoreProvider({
  children,
}: {
  children: React.ReactNode;
}) {
  const { galleryId } = useDirectoriesStore();
  const apiClient = useApiClient();
  const meStore = useMeStore();
  const { authenticated, loading } = useAuthenticationStore();
  const store = useMemo(() => {
    const galleryMemberService = new GalleryMemberController(apiClient);
    return new MembersStore(galleryMemberService, galleryId, meStore);
  }, [apiClient, galleryId, meStore]);
  useEffect(() => {
    if (authenticated && !loading) void store.loadMembers();
  }, [authenticated, loading, store]);
  return (
    <MembersStoreContext value={store}>
      {children}
    </MembersStoreContext>
  );
}

export function useMembersStore() {
  const store = use(MembersStoreContext);
  if (!store) throw new Error("No MembersStoreContext provided");
  return store;
}
