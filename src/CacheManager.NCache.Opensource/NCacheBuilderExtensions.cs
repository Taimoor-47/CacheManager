using System;
using CacheManager.NCache;

namespace CacheManager.Core
{
    /// <summary>
    /// Convenience configuration builder extensions for the official
    /// <c>CacheManager.NCache.OSS</c> package.
    /// <para>
    /// The package ships the <see cref="NCacheCacheHandle{TCacheValue}"/>, <see cref="NCacheCacheBackplane"/>
    /// and <see cref="NCacheOptions"/> types but is configured through the generic
    /// <c>WithHandle(typeof(NCacheCacheHandle&lt;&gt;), ...)</c> / <c>WithBackplane(typeof(NCacheCacheBackplane), ...)</c>
    /// calls. These wrappers provide a strongly typed, discoverable fluent API instead.
    /// </para>
    /// </summary>
    public static class NCacheBuilderExtensions
    {
        private const string DefaultHandleName = "ncache";
        private const string DefaultTopicName = "CacheManagerBackplane";

        /// <summary>
        /// Adds an NCache cache handle using the given <paramref name="options"/>.
        /// </summary>
        /// <param name="part">The builder part.</param>
        /// <param name="options">The NCache connection options.</param>
        /// <param name="isBackplaneSource">
        /// Set to <c>true</c> if this handle should be the backplane source. Usually <c>true</c> for the
        /// distributed NCache handle in a multi-tier (L1 in-memory + L2 NCache) setup.
        /// </param>
        /// <returns>The handle builder part.</returns>
        /// <exception cref="ArgumentNullException">If <paramref name="part"/> or <paramref name="options"/> is null.</exception>
        public static ConfigurationBuilderCacheHandlePart WithNCacheHandle(
            this ConfigurationBuilderCachePart part, NCacheOptions options, bool isBackplaneSource = true)
            => WithNCacheHandle(part, DefaultHandleName, options, isBackplaneSource);

        /// <summary>
        /// Adds an NCache cache handle with the given <paramref name="handleName"/>.
        /// </summary>
        /// <param name="part">The builder part.</param>
        /// <param name="handleName">The name of the cache handle.</param>
        /// <param name="options">The NCache connection options.</param>
        /// <param name="isBackplaneSource">Set to <c>true</c> if this handle should be the backplane source.</param>
        /// <returns>The handle builder part.</returns>
        /// <exception cref="ArgumentNullException">If <paramref name="part"/> or <paramref name="options"/> is null.</exception>
        public static ConfigurationBuilderCacheHandlePart WithNCacheHandle(
            this ConfigurationBuilderCachePart part, string handleName, NCacheOptions options, bool isBackplaneSource = true)
        {
            if (part == null)
            {
                throw new ArgumentNullException(nameof(part));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            return part.WithHandle(typeof(NCacheCacheHandle<>), handleName, isBackplaneSource, options);
        }

        /// <summary>
        /// Adds the NCache Pub/Sub backplane which keeps the in-process cache handles in sync across
        /// cluster nodes.
        /// </summary>
        /// <param name="part">The builder part.</param>
        /// <param name="options">The NCache connection options (share the same instance as the handle).</param>
        /// <param name="topicName">The NCache topic name used for backplane messages.</param>
        /// <returns>The builder part.</returns>
        /// <exception cref="ArgumentNullException">If <paramref name="part"/> or <paramref name="options"/> is null.</exception>
        public static ConfigurationBuilderCachePart WithNCacheBackplane(
            this ConfigurationBuilderCachePart part, NCacheOptions options, string topicName = DefaultTopicName)
        {
            if (part == null)
            {
                throw new ArgumentNullException(nameof(part));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            // CacheName is used as the backplane configuration key; the options are passed through as a
            // backplane type argument so the backplane connects with the same settings as the handle.
            return part.WithBackplane(typeof(NCacheCacheBackplane), options.CacheName, topicName, options);
        }
    }
}
