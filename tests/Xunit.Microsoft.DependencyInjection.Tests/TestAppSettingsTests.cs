using Microsoft.Extensions.Configuration.Json;

namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// <see cref="TestAppSettings"/> entries without a file name are ignored when the fixture builds its
/// configuration root.
/// </summary>
public class TestAppSettingsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void EntryWithoutFilename_IsSkippedEvenWhenRequired(string? filename)
    {
        using var fixture = new SettingsFixture(new TestAppSettings { Filename = filename, IsOptional = false });

        fixture.GetServiceProvider();

        Assert.Empty(fixture.ConfigurationBuilder.Sources.OfType<JsonConfigurationSource>());
        Assert.NotNull(fixture.Configuration);
    }

    [Fact]
    public void EntriesWithoutFilename_DoNotStopTheOtherFilesFromLoading()
    {
        using var fixture = new SettingsFixture(
            new TestAppSettings { Filename = null },
            new TestAppSettings { Filename = string.Empty },
            new TestAppSettings { Filename = "appsettings.json" });

        fixture.GetServiceProvider();

        var source = Assert.Single(fixture.ConfigurationBuilder.Sources.OfType<JsonConfigurationSource>());
        Assert.Equal("appsettings.json", source.Path);
        Assert.Equal("from-appsettings", fixture.Configuration!["Marker"]);
    }

    private sealed class SettingsFixture(params TestAppSettings[] settings) : TestBedFixture
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }

        protected override IEnumerable<TestAppSettings> GetTestAppSettings() => settings;
    }
}
