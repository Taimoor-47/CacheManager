using System;
using System.Collections.Generic;
using CacheManager.Core;
using CacheManager.NCache;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CacheManager.NCache.Tests
{
    /// <summary>
    /// Shared fixture that builds the <see cref="NCacheOptions"/> used by the integration tests and
    /// probes whether an NCache cluster is actually reachable.
    /// <para>
    /// Connectivity is configured via environment variables so the tests can run against any cluster:
    /// <list type="bullet">
    /// <item><description><c>NCACHE_TEST_CACHE</c> — the cache name (default <c>demoCache</c>).</description></item>
    /// <item><description><c>NCACHE_TEST_SERVER</c> — the server IP/host (default <c>127.0.0.1</c>).</description></item>
    /// <item><description><c>NCACHE_TEST_PORT</c> — the client port (default <c>9800</c>).</description></item>
    /// </list>
    /// When no cluster is reachable, <see cref="Available"/> is <c>false</c> and the tests skip
    /// themselves instead of failing, so the suite is safe to run in CI without NCache installed.
    /// </para>
    /// </summary>
    public sealed class NCacheTestFixture : IDisposable
    {
        public NCacheTestFixture()
        {
            LoggerFactory = NullLoggerFactory.Instance;

            var cacheName = Environment.GetEnvironmentVariable("NCACHE_TEST_CACHE") ?? "demoCache";
            var server = Environment.GetEnvironmentVariable("NCACHE_TEST_SERVER") ?? "127.0.0.1";
            var port = int.TryParse(Environment.GetEnvironmentVariable("NCACHE_TEST_PORT"), out var p) ? p : 9800;

            Options = new NCacheOptions
            {
                CacheName = cacheName,
                ServerList = new List<NCacheOptions.ServerConfig>
                {
                    new NCacheOptions.ServerConfig { Ip = server, Port = port }
                }
            };

            // Probe connectivity once. We swallow any error and only record availability.
            try
            {
                using (var probe = CreateNCacheManager())
                {
                    probe.Put("__probe__", "ok");
                    Available = probe.Get("__probe__") == "ok";
                    probe.Remove("__probe__");
                }

                if (!Available)
                {
                    SkipReason = "NCache probe did not return the expected value.";
                }
            }
            catch (Exception ex)
            {
                Available = false;
                SkipReason = $"NCache cluster not reachable ({Options.CacheName} @ {server}:{port}): {ex.Message}";
            }
        }

        /// <summary>Gets a value indicating whether an NCache cluster is reachable.</summary>
        public bool Available { get; }

        /// <summary>Gets the reason the tests are skipped, when <see cref="Available"/> is <c>false</c>.</summary>
        public string SkipReason { get; } = "NCache cluster not available.";

        /// <summary>The shared connection options.</summary>
        public NCacheOptions Options { get; }

        /// <summary>The logger factory used by the cache managers under test.</summary>
        public ILoggerFactory LoggerFactory { get; }

        /// <summary>
        /// Builds a single-tier cache manager backed only by the NCache handle.
        /// </summary>
        public ICacheManager<string> CreateNCacheManager()
            => CacheFactory.Build<string>(
                "ncacheOnly",
                settings => settings.WithNCacheHandle(Options, isBackplaneSource: false),
                LoggerFactory);

        /// <summary>
        /// Builds a two-tier cache manager: an in-process dictionary handle (L1) in front of the
        /// distributed NCache handle (L2).
        /// </summary>
        public ICacheManager<string> CreateMultiTierManager(string name)
            => CacheFactory.Build<string>(
                name,
                settings => settings
                    .WithDictionaryHandle()
                    .And
                    .WithNCacheHandle(Options, isBackplaneSource: false),
                LoggerFactory);

        /// <summary>
        /// Builds a two-tier cache manager (in-process dictionary L1 + distributed NCache L2) that also
        /// participates in the NCache Pub/Sub backplane on the given <paramref name="topic"/>.
        /// <para>
        /// Two managers built with the same <paramref name="topic"/> represent two application nodes
        /// sharing the same distributed cache; the backplane keeps their L1 caches in sync.
        /// </para>
        /// </summary>
        public ICacheManager<string> CreateMultiTierManagerWithBackplane(string name, string topic)
            => CacheFactory.Build<string>(
                name,
                settings => settings
                    .WithDictionaryHandle()
                    .And
                    // The distributed NCache handle must be the backplane source.
                    .WithNCacheHandle(Options, isBackplaneSource: true)
                    .And
                    .WithNCacheBackplane(Options, topic),
                LoggerFactory);

        public void Dispose()
        {
        }
    }
}
