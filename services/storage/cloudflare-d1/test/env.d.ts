declare namespace Cloudflare {
  interface Env {
    ACCESS_KEY: string;
    TEST_MIGRATIONS: import("cloudflare:test").D1Migration[];
  }
}
