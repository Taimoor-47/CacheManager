using Xunit;

namespace CacheManager.NCache.Tests
{
    /// <summary>
    /// xUnit collection definition so the (relatively expensive) <see cref="NCacheTestFixture"/> —
    /// including its single connectivity probe — is shared across all NCache integration test classes.
    /// </summary>
    [CollectionDefinition("ncache")]
    public class NCacheCollection : ICollectionFixture<NCacheTestFixture>
    {
    }
}
