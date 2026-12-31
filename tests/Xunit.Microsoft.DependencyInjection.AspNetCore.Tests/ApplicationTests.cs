using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Configuration.Json;
using System.Net.Http.Json;
using Xunit.Microsoft.DependencyInjection.Logging;

namespace Xunit.Microsoft.DependencyInjection.AspNetCore.Tests;

/// <summary>
/// The services and the configuration of the application: what stays as it is, what the fixture replaces, and that
/// the machine does not matter (see <see cref="Machine"/>).
/// </summary>
public class ApplicationTests
{
    [Fact]
    public async Task ServiceOfTheFixture_ReplacesTheOneOfTheApplication_AndIsTheSameInstance()
    {
        await using var fixture = await new ConfigurableFixture { Services = services => services.AddSingleton<IGreeter>(new FakeGreeter()) }.StartAsync();

        Assert.Equal("Hello from the test", await fixture.GetAsync("/"));
        Assert.Same(fixture.Server.Services.GetRequiredService<IGreeter>(), fixture.GetService<IGreeter>());
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public async Task Validation_IsUpToTheApplication(string environment, bool validates)
    {
        await using var fixture = await new ConfigurableFixture { Environment = environment }.StartAsync();

        if (validates)
        {
            Assert.Throws<InvalidOperationException>(() => fixture.GetService<ScopedService>());
        }
        else
        {
            Assert.NotNull(fixture.GetService<ScopedService>());
        }
        Assert.NotNull(fixture.GetScopedService<ScopedService>());
    }

    [Fact]
    public async Task RegistrationsAreValidated_WhenTheApplicationStarts()
    {
        await using var fixture = new ConfigurableFixture { Services = services => services.AddSingleton<NeedsAnUnknownService>() };

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => fixture.StartAsync());

        Assert.Contains(nameof(NeedsAnUnknownService), exception.ToString());
    }

    private sealed class NeedsAnUnknownService(IFormatProvider unknown)
    {
        public IFormatProvider Unknown { get; } = unknown;
    }

    [Fact]
    public async Task WithoutAReplacement_TheApplicationUsesItsOwnService()
    {
        await using var fixture = await new ConfigurableFixture().StartAsync();

        Assert.Equal("Hello from the application", await fixture.GetAsync("/"));
        Assert.IsType<Greeter>(fixture.GetService<IGreeter>());
    }

    [Fact]
    public async Task AddServices_ComesAfterConfigureWebHost_AndSeesAllRegistrations()
    {
        var seen = 0;
        await using var fixture = await new ConfigurableFixture
        {
            WebHost = builder => builder.ConfigureTestServices(services => services.AddSingleton<IGreeter>(new FakeGreeter("from ConfigureWebHost"))),
            Services = services =>
            {
                seen = services.Count(service => service.ServiceType == typeof(IGreeter));
                services.AddSingleton<IGreeter>(new FakeGreeter("from AddServices"));
            },
        }.StartAsync();

        Assert.Equal(2, seen);
        Assert.Equal("from AddServices", await fixture.GetAsync("/"));
    }

    [Fact]
    public async Task EnvironmentApplicationNameAndContentRoot_DoNotDependOnTheMachine()
    {
        await using var fixture = await new ConfigurableFixture().StartAsync();

        var (environment, name, contentRoot) = await GetEnvironmentAsync(fixture);

        Assert.Equal("Development", environment);
        Assert.Equal("MinimalApiTestApp", name);
        // The folder of the project of the application, where its views and static files are.
        Assert.True(File.Exists(Path.Combine(contentRoot, "Program.cs")), contentRoot);
        Assert.Equal("development", fixture.Configuration!["AppSettingsLevel"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OtherEnvironment_IsUsedFromTheStart(bool inConfigureWebHost)
    {
        await using var fixture = await new ConfigurableFixture
        {
            Environment = inConfigureWebHost ? null : "Testing",
            WebHost = builder => _ = inConfigureWebHost ? builder.UseEnvironment("Testing") : builder,
        }.StartAsync();

        Assert.Equal("Testing", (await GetEnvironmentAsync(fixture)).Environment);
        Assert.Equal("general", fixture.Configuration!["AppSettingsLevel"]);
    }

    /// <summary>It would run in the environment that the machine is set up for, with other settings, such as another database.</summary>
    [Fact]
    public async Task ApplicationThatIgnoresItsArguments_FailsInsteadOfUsingAnotherEnvironment()
    {
        await using var fixture = new ConfigurableFixture { Mode = "IgnoreArguments" };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.StartAsync());

        Assert.StartsWith("The application runs in the environment Staging, but ConfigurableFixture asks for Development.", exception.Message);
        Assert.Contains("WebApplication.CreateBuilder(args)", exception.Message);
        Assert.DoesNotContain("worker started", fixture.Events.All);
    }

    [Fact]
    public async Task ApplicationThatIgnoresItsArguments_RunsIfTheFixtureAsksForTheSameEnvironment()
    {
        await using var fixture = await new ConfigurableFixture { Mode = "IgnoreArguments", Environment = "Staging" }.StartAsync();

        Assert.Equal("Hello from the application", await fixture.GetAsync("/"));
    }

    [Fact]
    public async Task SourcesOfTheFixture_ComeBetweenTheFilesOfTheApplicationAndTheEnvironmentVariables()
    {
        string? seenBySecrets = null;
        await using var fixture = new ConfigurableFixture
        {
            Files = [new() { Filename = "extra.json" }],
            Secrets = secrets =>
            {
                var earlier = secrets.Build();
                seenBySecrets = $"{earlier["OnlyInApplication"]} {earlier["Setting"]} {earlier["OnlyInBuilder"]}";
                secrets.AddInMemoryCollection([new("Secret", "from-secrets"), new("FromVariable", "from-secrets"), new("Last", "from-secrets")]);
            },
            WebHost = builder => builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection([new("Last", "from-web-host")])),
        };
        fixture.ConfigurationBuilder.AddInMemoryCollection(
            [new("Setting", "from-builder"), new("AppSettingsLevel", "from-builder"), new("OnlyInBuilder", "from-builder"), new("Secret", "from-builder")]);
        await fixture.StartAsync();

        Assert.Equal("from-application from-extra from-builder", seenBySecrets);
        Assert.Equal("from-application", await fixture.GetAsync("/settings/OnlyInApplication"));
        Assert.Equal("from-builder", await fixture.GetAsync("/settings/AppSettingsLevel"));
        Assert.Equal("from-extra", await fixture.GetAsync("/settings/Setting"));
        Assert.Equal("from-secrets", await fixture.GetAsync("/settings/Secret"));
        Assert.Equal("from-variable", await fixture.GetAsync("/settings/FromVariable"));
        Assert.Equal("from-web-host", await fixture.GetAsync("/settings/Last"));
        Assert.Equal("from-secrets", fixture.Configuration!["Secret"]);
        Assert.Same(fixture.GetService<IConfiguration>(), fixture.Configuration);
    }

    /// <summary>The documentation explains this limit. If the first assertion fails, it no longer exists.</summary>
    [Fact]
    public async Task WhatProgramReadsBeforeItBuildsTheHost_OnlyComesFromUseSetting()
    {
        await using var withFile = await new ConfigurableFixture { Files = [new() { Filename = "extra.json" }] }.StartAsync();
        await using var withSetting = await new ConfigurableFixture { WebHost = builder => builder.UseSetting("Setting", "from-use-setting") }.StartAsync();

        Assert.Equal("from-application", await withFile.GetAsync("/early"));
        Assert.Equal("from-use-setting", await withSetting.GetAsync("/early"));
        Assert.Equal("from-use-setting", await withSetting.GetAsync("/settings/Setting"));
    }

    [Fact]
    public async Task LogsAndCtrlC_StayInTheTest_AndTheApplicationKeepsItsOwnProvider()
    {
        await using var fixture = await new ConfigurableFixture().StartAsync();

        Assert.Equal(
            [typeof(NullLoggerProvider), typeof(OutputLoggerProvider)],
            fixture.GetService<IEnumerable<ILoggerProvider>>()!.Select(provider => provider.GetType()));
        Assert.DoesNotContain("Console", Assert.Single(fixture.GetService<IEnumerable<IHostLifetime>>()!).GetType().Name);
    }

    [Fact]
    public async Task LoggingProviderAndLifetime_OfTheUser_AreKept()
    {
        await using var fixture = await new ConfigurableFixture
        {
            WebHost = builder => builder.ConfigureLogging(logging => logging.AddConsole()),
            Services = services => services.AddSingleton<IHostLifetime, OwnLifetime>(),
        }.StartAsync();

        Assert.Contains(fixture.GetService<IEnumerable<ILoggerProvider>>()!, provider => provider.GetType().Name == "ConsoleLoggerProvider");
        Assert.IsType<OwnLifetime>(fixture.GetService<IHostLifetime>());
    }

    [Fact]
    public async Task ConfigurationFiles_AreNotWatched()
    {
        await using var fixture = await new ConfigurableFixture().StartAsync();

        var files = ((IConfigurationBuilder)fixture.Configuration!).Sources.OfType<JsonConfigurationSource>().ToArray();

        Assert.NotEmpty(files);
        Assert.DoesNotContain(files, file => file.ReloadOnChange);
    }

    [Fact]
    public async Task ScopedServices_AreNotResolvedFromTheRootContainer_UnlessTheFixtureSaysSo()
    {
        await using var fixture = await new ConfigurableFixture().StartAsync();
        await using var other = await new ConfigurableFixture { Options = new ServiceProviderOptions() }.StartAsync();

        Assert.Throws<InvalidOperationException>(() => fixture.GetService<ScopedService>());
        Assert.NotNull(fixture.GetScopedService<ScopedService>(TestContext.Current.TestOutputHelper!));
        Assert.NotNull(other.GetService<ScopedService>());
    }

    [Fact]
    public async Task OtherContainer_FailsWithAClearError_BeforeAnythingRuns()
    {
        await using var fixture = new ConfigurableFixture { Mode = "OtherContainer" };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.StartAsync());

        Assert.StartsWith("ConfigurableFixture cannot use the container", exception.Message);
        Assert.DoesNotContain("worker started", fixture.Events.All);
    }

    [Fact]
    public async Task ClientOptions_AreUsed()
    {
        await using var fixture = await new ConfigurableFixture().StartAsync();

        Assert.Equal("http://localhost/", fixture.CreateClient().BaseAddress!.ToString());
        Assert.Equal("https://example.org/", fixture.CreateClient(new() { BaseAddress = new("https://example.org") }).BaseAddress!.ToString());
    }

    [Fact]
    public async Task HostBuilderApplication_IsConfiguredInTheSameWay()
    {
        await using var fixture = new HostBuilderFixture();
        fixture.ConfigurationBuilder.AddInMemoryCollection([new("Setting", "from-builder"), new("FromVariable", "from-builder")]);
        await fixture.InitializeAsync();

        Assert.Equal("from the test", await fixture.CreateClient().GetStringAsync("/", TestContext.Current.CancellationToken));
        Assert.Equal("Development", fixture.GetService<IHostEnvironment>()!.EnvironmentName);
        Assert.Equal("from-builder", fixture.Configuration!["Setting"]);
        Assert.Equal("from-application", fixture.Configuration["OnlyInApplication"]);
        Assert.Equal("from-variable", fixture.Configuration["FromVariable"]);
        Assert.IsType<OutputLoggerProvider>(Assert.Single(fixture.GetService<IEnumerable<ILoggerProvider>>()!));
    }

    private static async Task<(string Environment, string Name, string ContentRoot)> GetEnvironmentAsync(ConfigurableFixture fixture)
    {
        var values = await fixture.CreateClient().GetFromJsonAsync<string[]>("/environment", TestContext.Current.CancellationToken);
        return (values![0], values[1], values[2]);
    }

    private sealed class HostBuilderFixture : TestBedWebApplicationFixture<HostBuilderTestApp.Program>
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services.AddSingleton<HostBuilderTestApp.IMessage>(new HostBuilderTestApp.Message("from the test"));
    }

    private sealed class OwnLifetime : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
