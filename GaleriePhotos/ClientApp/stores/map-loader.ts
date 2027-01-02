import { action, makeObservable, observable } from "mobx";

type LoaderResult<T> = { ok: true; value: T } | { ok: false; value?: never };

export class MapLoader<T, Parameters extends unknown[]> {
  private readonly values = new Map<string, T | null>();
  private readonly loading = new Set<string>();
  private version = 0;
  readonly cache = {
    clear: () => this.clear(),
  };

  constructor(
    private readonly loader: (...parameters: Parameters) => Promise<LoaderResult<T>>
  ) {
    makeObservable<this, "version" | "setValue" | "clear">(this, {
      version: observable,
      setValue: action,
      clear: action,
    });
  }

  getValue(...parameters: Parameters): T | null {
    // Track one observable revision while keeping the keyed cache as a plain Map.
    void this.version;
    const key = JSON.stringify(parameters);
    if (this.values.has(key)) return this.values.get(key) ?? null;

    if (!this.loading.has(key)) {
      this.loading.add(key);
      void this.load(parameters, key);
    }
    return null;
  }

  private async load(parameters: Parameters, key: string) {
    try {
      const result = await this.loader(...parameters);
      this.setValue(key, result.ok ? result.value : null);
    } catch (error) {
      console.error("MapLoader: Error loading value:", error);
      this.setValue(key, null);
    } finally {
      this.loading.delete(key);
    }
  }

  private setValue(key: string, value: T | null) {
    this.values.set(key, value);
    this.version++;
  }

  private clear() {
    this.values.clear();
    this.loading.clear();
    this.version++;
  }

  getCached(filter?: (parameters: Parameters) => boolean) {
    const entries = Array.from(this.values)
      .filter(([, value]) => value !== null)
      .map(([key, value]) => [JSON.parse(key) as Parameters, value as T] as const);
    return filter ? entries.filter(([parameters]) => filter(parameters)) : entries;
  }

  getCachedValues() {
    return Array.from(this.values.values()).filter((value): value is T => value !== null);
  }

  updateCache(parameters: Parameters, value: T) {
    this.setValue(JSON.stringify(parameters), value);
  }
}
