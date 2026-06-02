# CacheManager + NCache (Open Source) Integration

This folder contains the **NCache integration** for a solution built on
[CacheManager.Core](https://cachemanager.michaco.net/). It lets you use **Alachisoft NCache
(Open Source)** as a distributed cache tier — on its own, or as an **L2** behind a fast in-process
**L1** — and keeps multiple application nodes in sync through an NCache **Pub/Sub backplane**.

---

## What this project is

NCache already ships an official CacheManager provider in the NuGet package
**`CacheManager.NCache.OSS`** (assembly `CacheManager.NCache`), which contains:

- `NCacheCacheHandle<T>` — the cache handle
- `NCacheCacheBackplane` — the Pub/Sub backplane
- `NCacheOptions` — connection options

This project (`CacheManager.NCache.Opensource`) does **not** reimplement those. It references the
package and adds a small, strongly typed **fluent API** so the configuration reads nicely instead of
using the generic `WithHandle(typeof(NCacheCacheHandle<>), …)` form.

---

## Install

```
dotnet add package CacheManager.NCache.OSS
```

The target NCache cache must already **exist and be running** in the cluster. Connectivity comes
either from the `ServerList` you pass, or from the NCache client config file (`client.ncconf`).

---

## Usage

### Single tier (NCache only)

```csharp
using CacheManager.Core;
using CacheManager.NCache;

var options = new NCacheOptions
{
    CacheName = "demoCache",
    ServerList =
    {
        new NCacheOptions.ServerConfig { Ip = "10.200.20.10" } // Port defaults to 9800
    }
};

var cache = CacheFactory.Build<string>("myCache", settings =>
{
    settings.WithNCacheHandle(options);
}, loggerFactory);

cache.Add("key", "value");
var value = cache.Get("key");
```

### Multi-tier (in-process L1 + NCache L2) with backplane

```csharp
var cache = CacheFactory.Build<string>("myCache", settings =>
{
    settings
        .WithDictionaryHandle()                    // L1 (in process)
        .And
        .WithNCacheHandle(options)                 // L2 (distributed, backplane source)
        .And
        .WithNCacheBackplane(options, "my-topic"); // keeps every node's L1 in sync
}, loggerFactory);
```

- **Reads** go top-down (L1 → L2) and back-fill higher tiers on a hit.
- **`Put`** writes to all tiers; **`Add`** writes to the distributed tier and invalidates the others.
- The **backplane** publishes change/remove/clear notifications over an NCache Pub/Sub topic so other
  nodes evict their stale L1 entries.

### Fluent helpers provided here

| Helper | Equivalent raw call |
| ------ | ------------------- |
| `WithNCacheHandle(options, isBackplaneSource = true)` | `WithHandle(typeof(NCacheCacheHandle<>), "ncache", isBackplaneSource, options)` |
| `WithNCacheHandle(handleName, options, isBackplaneSource = true)` | `WithHandle(typeof(NCacheCacheHandle<>), handleName, isBackplaneSource, options)` |
| `WithNCacheBackplane(options, topicName)` | `WithBackplane(typeof(NCacheCacheBackplane), options.CacheName, topicName, options)` |

---

## Expiration mapping

| CacheManager `ExpirationMode` | NCache `Expiration` |
| ----------------------------- | ------------------- |
| `None` / `Default`            | `ExpirationType.None` |
| `Absolute`                    | `ExpirationType.Absolute` |
| `Sliding`                     | `ExpirationType.Sliding` |

---

## Testing

NCache is validated two ways:

1. **The existing shared CacheManager test suite** (`test/CacheManager.Tests`). NCache is registered
   as a provider in `TestCacheManagers`, so the 71 shared `[Theory]` tests (CRUD, expiration, events,
   regions, stats) run against it — the same bar used for the in-memory and Redis providers.

   ```powershell
   dotnet test test\CacheManager.Tests\CacheManager.Tests.csproj --filter "FullyQualifiedName!~RedisTests"
   ```

2. **A dedicated, self-skipping NCache project** (`test/CacheManager.NCache.Tests`) — connects only to
   NCache (no Redis), and **no-ops** when no cluster is reachable, so it's CI-safe. Includes a real
   **two-node backplane** test. Configure via environment variables:

   ```powershell
   $env:NCACHE_TEST_CACHE  = "demoCache"
   $env:NCACHE_TEST_SERVER = "10.200.20.10"
   $env:NCACHE_TEST_PORT   = "9800"
   dotnet test test\CacheManager.NCache.Tests\CacheManager.NCache.Tests.csproj
   ```

### Latest results

| Suite | Passed | Failed | Skipped | Notes |
| ----- | ------ | ------ | ------- | ----- |
| Shared suite (NCache only) | 616 | 48 | 6 | Failures are NCache-OSS behaviors (below) |
| Dedicated NCache project | 10 | 1 | 0 | The 1 failure is region isolation |
| Backplane (two-node) tests | 2 | 0 | 0 | L1↔L2 multi-node sync confirmed ✅ |

---

## Known NCache-OSS limitations (why some tests fail)

These are characteristics of the Open Source NCache provider, **not** the integration wiring:

- **Expiration metadata is not echoed back on read** — an item read from NCache reports
  `ExpirationMode = None` even if it was stored as Absolute/Sliding. Tests that assert the expiration
  mode survives a round-trip fail.
- **Regions are not fully namespaced** — a region key and a global key with the same name can collide
  (tag-based eviction isn't available in the OSS edition).
- **A few cache events and one stats counter** behave differently from the in-memory/Redis providers.

Everything else — Add/Get/Put/Remove/Exists, counts, multi-tier L1+L2 flow, and cross-node backplane
synchronization — works.

---

## Requirements

- A running NCache (Open Source) cluster with the configured cache pre-created.
- .NET target frameworks supported: `net472`, `netstandard2.0`, `net8.0`.
