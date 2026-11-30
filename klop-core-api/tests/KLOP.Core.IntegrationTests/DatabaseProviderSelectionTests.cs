using KLOP.Core.Infrastructure.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KLOP.Core.IntegrationTests;

public sealed class DatabaseProviderSelectionTests
{
    [Fact]
    public void UnsupportedProviderFailsClosedDuringRegistration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KlopCore:Database:Provider"] = "Oracle"
            })
            .Build();

        Assert.Throws<InvalidOperationException>(
            () =>
            {
                new ServiceCollection().AddCoreInfrastructure(configuration);
            });
    }

    [Fact]
    public void SqlServerSelectionWithoutApprovedConnectionStringRemainsOnHold()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KlopCore:Database:Provider"] = "SqlServer"
            })
            .Build();

        var exception = Assert.Throws<InvalidOperationException>(
            () =>
            {
                new ServiceCollection().AddCoreInfrastructure(configuration);
            });

        Assert.Contains("HOLD", exception.Message, StringComparison.Ordinal);
    }
}
