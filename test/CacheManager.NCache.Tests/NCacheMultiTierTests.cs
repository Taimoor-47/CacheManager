using System;
using System.Diagnostics;
using System.Threading;
using CacheManager.Core;
using Xunit;

namespace CacheManager.NCache.Tests
{
    /// <summary>
    /// Integration tests for the multi-tier scenario: an in-process dictionary handle (L1) in front of
    /// the distributed NCache handle (L2). These validate the top-down search / bottom-up back-fill
    /// behaviour as well as cross-instance consistency through the shared L2.
    /// </summary>
    [Collection("ncache")]
    public class NCacheMultiTierTests
    {
        private readonly NCacheTestFixture _fixture;

        public NCacheMultiTierTests(NCacheTestFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public void Put_writes_to_all_tiers_and_get_reads_back()
        {
            if (!_fixture.Available) { return; } // integration test: requires a live NCache cluster

            using var cache = _fixture.CreateMultiTierManager("mt-putget");
            var key = UniqueKey();

            cache.Put(key, "value");

            // Reads from L1 first; value must be present.
            Assert.Equal("value", cache.Get(key));

            cache.Remove(key);
            Assert.Null(cache.Get(key));
        }

        [Fact]
        public void Value_written_on_one_instance_is_visible_on_another_via_shared_L2()
        {
            if (!_fixture.Available) { return; } // integration test: requires a live NCache cluster

            // Two independent managers (separate L1 caches) sharing the same distributed L2.
            using var writer = _fixture.CreateMultiTierManager("mt-writer");
            using var reader = _fixture.CreateMultiTierManager("mt-reader");
            var key = UniqueKey();

            writer.Put(key, "shared-value");

            // The reader's L1 is empty, so this can only succeed if the item is fetched from the
            // shared NCache (L2) and then back-filled into the reader's L1.
            Assert.Equal("shared-value", reader.Get(key));

            // Second read should now hit the reader's L1 and still be correct.
            Assert.Equal("shared-value", reader.Get(key));

            writer.Remove(key);
        }

        [Fact]
        public void Remove_propagates_to_distributed_tier()
        {
            if (!_fixture.Available) { return; } // integration test: requires a live NCache cluster

            using var manager = _fixture.CreateMultiTierManager("mt-remove");
            using var observer = _fixture.CreateNCacheManager(); // looks directly at L2
            var key = UniqueKey();

            manager.Put(key, "value");
            Assert.Equal("value", observer.Get(key));

            manager.Remove(key);

            // Removal must reach the distributed tier, not just L1.
            Assert.Null(observer.Get(key));
        }

        [Fact]
        public void Backplane_update_on_one_node_invalidates_the_other_nodes_L1()
        {
            if (!_fixture.Available) { return; } // integration test: requires a live NCache cluster

            // Same topic => the two managers behave like two application nodes sharing one L2.
            var topic = "bp-" + Guid.NewGuid().ToString("N");
            using var nodeA = _fixture.CreateMultiTierManagerWithBackplane("bp-a", topic);
            using var nodeB = _fixture.CreateMultiTierManagerWithBackplane("bp-b", topic);
            var key = UniqueKey();

            // Warm both L1 caches with the same value.
            nodeA.Put(key, "v1");
            Assert.Equal("v1", nodeA.Get(key));
            Assert.Equal("v1", nodeB.Get(key)); // pulled from shared L2, back-filled into B's L1

            // Update on A. The backplane should notify B and evict the stale entry from B's L1.
            nodeA.Put(key, "v2");

            // B must eventually serve the new value (its L1 was invalidated, so Get falls through to L2).
            var synced = WaitUntil(() => (string)nodeB.Get(key) == "v2", TimeSpan.FromSeconds(15));
            Assert.True(synced, "Node B did not observe the updated value via the NCache backplane within the timeout.");

            nodeA.Remove(key);
        }

        [Fact]
        public void Backplane_remove_on_one_node_invalidates_the_other_nodes_L1()
        {
            if (!_fixture.Available) { return; } // integration test: requires a live NCache cluster

            var topic = "bp-" + Guid.NewGuid().ToString("N");
            using var nodeA = _fixture.CreateMultiTierManagerWithBackplane("bp-a", topic);
            using var nodeB = _fixture.CreateMultiTierManagerWithBackplane("bp-b", topic);
            var key = UniqueKey();

            // Warm both L1 caches.
            nodeA.Put(key, "v1");
            Assert.Equal("v1", nodeA.Get(key));
            Assert.Equal("v1", nodeB.Get(key));

            // Remove on A. The backplane should cause B to drop the key from its L1 as well.
            nodeA.Remove(key);

            var synced = WaitUntil(() => nodeB.Get(key) == null, TimeSpan.FromSeconds(15));
            Assert.True(synced, "Node B still served a removed value from its L1; the backplane did not synchronize the removal.");
        }

        /// <summary>
        /// Polls <paramref name="condition"/> until it returns <c>true</c> or the <paramref name="timeout"/>
        /// elapses. Needed because backplane propagation is asynchronous (a Pub/Sub message round-trip).
        /// </summary>
        private static bool WaitUntil(Func<bool> condition, TimeSpan timeout)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < timeout)
            {
                if (condition())
                {
                    return true;
                }

                Thread.Sleep(150);
            }

            return condition();
        }

        private static string UniqueKey() => "mt-" + Guid.NewGuid().ToString("N");
    }
}
