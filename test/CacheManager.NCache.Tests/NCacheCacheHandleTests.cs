using System;
using System.Threading;
using CacheManager.Core;
using Xunit;

namespace CacheManager.NCache.Tests
{
    /// <summary>
    /// Integration tests for <see cref="NCacheCacheHandle{TCacheValue}"/> covering the basic cache
    /// operations, expiration semantics and region handling.
    /// <para>These require a reachable NCache cluster; otherwise each test skips itself.</para>
    /// </summary>
    [Collection("ncache")]
    public class NCacheCacheHandleTests
    {
        private readonly NCacheTestFixture _fixture;

        public NCacheCacheHandleTests(NCacheTestFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public void Add_Get_Update_Delete_roundtrip()
        {
            if (!_fixture.Available) { return; } // integration test: requires a live NCache cluster

            using var cache = _fixture.CreateNCacheManager();
            var key = UniqueKey();

            // Add
            Assert.True(cache.Add(key, "v1"));
            Assert.Equal("v1", cache.Get(key));

            // Update (Put = upsert)
            cache.Put(key, "v2");
            Assert.Equal("v2", cache.Get(key));

            // Update via the version-safe Update API
            var updated = cache.Update(key, v => v + "-updated");
            Assert.Equal("v2-updated", updated);
            Assert.Equal("v2-updated", cache.Get(key));

            // Delete
            Assert.True(cache.Remove(key));
            Assert.Null(cache.Get(key));
            Assert.False(cache.Exists(key));
        }

        [Fact]
        public void Add_returns_false_when_key_already_exists()
        {
            if (!_fixture.Available) { return; } // integration test: requires a live NCache cluster

            using var cache = _fixture.CreateNCacheManager();
            var key = UniqueKey();

            Assert.True(cache.Add(key, "first"));
            Assert.False(cache.Add(key, "second"));

            // The original value must be untouched by the failed Add.
            Assert.Equal("first", cache.Get(key));

            cache.Remove(key);
        }

        [Fact]
        public void Exists_reflects_presence()
        {
            if (!_fixture.Available) { return; } // integration test: requires a live NCache cluster

            using var cache = _fixture.CreateNCacheManager();
            var key = UniqueKey();

            Assert.False(cache.Exists(key));
            cache.Put(key, "value");
            Assert.True(cache.Exists(key));

            cache.Remove(key);
            Assert.False(cache.Exists(key));
        }

        [Fact]
        public void Absolute_expiration_expires_after_timeout()
        {
            if (!_fixture.Available) { return; } // integration test: requires a live NCache cluster

            using var cache = _fixture.CreateNCacheManager();
            var key = UniqueKey();

            cache.Add(new CacheItem<string>(key, "value", ExpirationMode.Absolute, TimeSpan.FromSeconds(2)));

            // Still present well before the timeout.
            Assert.Equal("value", cache.Get(key));

            // Expired after the timeout (margin added for cluster sweep interval).
            Thread.Sleep(TimeSpan.FromSeconds(4));
            Assert.Null(cache.Get(key));
        }

        [Fact]
        public void Sliding_expiration_is_extended_on_access()
        {
            if (!_fixture.Available) { return; } // integration test: requires a live NCache cluster

            using var cache = _fixture.CreateNCacheManager();
            var key = UniqueKey();

            cache.Add(new CacheItem<string>(key, "value", ExpirationMode.Sliding, TimeSpan.FromSeconds(4)));

            // Keep accessing within the sliding window -> item stays alive.
            for (var i = 0; i < 3; i++)
            {
                Thread.Sleep(TimeSpan.FromSeconds(2));
                Assert.Equal("value", cache.Get(key));
            }

            // Stop accessing -> the window elapses and the item is gone.
            Thread.Sleep(TimeSpan.FromSeconds(7));
            Assert.Null(cache.Get(key));
        }

        [Fact]
        public void Region_keys_are_isolated_and_clearable()
        {
            if (!_fixture.Available) { return; } // integration test: requires a live NCache cluster

            using var cache = _fixture.CreateNCacheManager();
            var region = "region-" + Guid.NewGuid().ToString("N");
            var key = "k1";

            cache.Put(key, "global");
            cache.Put(key, "scoped", region);

            // The same key in a region is a distinct entry.
            Assert.Equal("global", cache.Get(key));
            Assert.Equal("scoped", cache.Get(key, region));

            // ClearRegion removes only the region entries.
            cache.ClearRegion(region);
            Assert.Null(cache.Get(key, region));
            Assert.Equal("global", cache.Get(key));

            cache.Remove(key);
        }

        private static string UniqueKey() => "test-" + Guid.NewGuid().ToString("N");
    }
}
