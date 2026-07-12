using Xunit;

namespace WalletApp.IntegrationTests;

/// <summary>
/// Shares a single <see cref="CustomWebApplicationFactory"/> (one PostgreSQL Testcontainer + one
/// host) across every integration test class, and makes xUnit run those classes sequentially rather
/// than each spinning up its own container/host in parallel. Parallel per-class startup was causing
/// intermittent "The entry point exited without ever building an IHost" failures under resource
/// contention. Rate limiting is disabled in the factory, so sharing one host does not cause 429s.
/// </summary>
[CollectionDefinition("Integration")]
public sealed class IntegrationCollection : ICollectionFixture<CustomWebApplicationFactory>
{
}
