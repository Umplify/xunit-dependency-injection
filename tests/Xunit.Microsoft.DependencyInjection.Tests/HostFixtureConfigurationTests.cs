using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Configuration.UserSecrets;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit.Microsoft.DependencyInjection.Logging;

// Makes the host look for user secrets in Development.
[assembly: UserSecretsId("xunit-microsoft-dependencyinjection-tests")]

namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// Which defaults of the generic host a <see cref="TestBedHostFixture"/> keeps, and which it replaces so that the
/// machine does not matter.
/// </summary>
public class HostFixtureConfigurationTests
{
    /// <summary>A machine that is set up for something else.</summary>
    static HostFixtureConfigurationTests()
    {
        Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", "Production");
        Environment.SetEnvironmentVariable("DOTNET_CONTENTROOT", Path.GetTempPath());
        Environment.SetEnvironmentVariable("DOTNET_APPLICATIONNAME", "Other");
        Environment.SetEnvironmentVariable("DOTNET_HostFixture__Prefixed", "from-dotnet-variable");
        Environment.SetEnvironmentVariable("HostFixture__Variable", "from-variable");
        Environment.SetEnvironmentVariable("HostFixture__Variable2", "from-variable");
    }

    [Fact]
    public async Task Environment_DoesNotDependOnTheMachine()
    {
        await using var fixture = await ConfigurableHostFixture.StartAsync();
        var environment = fixture.GetService<IHostEnvironment>()!;

        Assert.Equal("Development", environment.EnvironmentName);
        Assert.Equal(typeof(HostFixtureConfigurationTests).Assembly.GetName().Name, environment.ApplicationName);
        Assert.Equal(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), Path.TrimEndingDirectorySeparator(environment.ContentRootPath));
    }

    [Theory]
    [InlineData(null, "Development", "from-appsettings.Development")]
    [InlineData("Staging", "Staging", "from-appsettings")]
    [InlineData("Unknown", null, "from-appsettings")]
    public async Task JsonFiles_FollowTheEnvironment(string? environment, string? expectedEnvironment, string expectedMarker)
    {
        await using var fixture = await new ConfigurableHostFixture { Environment = environment }.StartAsync();

        Assert.Equal(expectedEnvironment, fixture.Configuration!["Host:Environment"]);
        Assert.Equal(expectedMarker, fixture.Configuration["Marker"]);
        Assert.Same(fixture.Configuration, fixture.GetService<IConfiguration>());
    }

    [Fact]
    public async Task Sources_OverrideEachOtherInTheDocumentedOrder()
    {
        var fixture = new ConfigurableHostFixture
        {
            Files = [new() { Filename = "extra.json" }, new() { Filename = "" }, new() { Filename = "missing.json", IsOptional = true }],
            Secrets = secrets => secrets.AddInMemoryCollection(
                [new("Marker", "from-secret"), new("HostFixture:Variable", "from-secret")]),
            Builder = builder =>
            {
                Assert.Equal("from-secret", builder.Configuration["Marker"]);
                builder.Configuration.AddInMemoryCollection([new("HostFixture:Variable2", "from-host")]);
            },
        };
        fixture.ConfigurationBuilder.AddInMemoryCollection(
            [new("Marker", "from-builder"), new("HostFixture:Prefixed", "from-builder"), new("HostFixture:Builder", "from-builder")]);

        await using var _ = await fixture.StartAsync();

        Assert.Equal("from-builder", fixture.Configuration!["HostFixture:Builder"]);
        Assert.Equal("from-dotnet-variable", fixture.Configuration["HostFixture:Prefixed"]);
        Assert.Equal("from-secret", fixture.Configuration["Marker"]);
        Assert.Equal("from-variable", fixture.Configuration["HostFixture:Variable"]);
        Assert.Equal("from-host", fixture.Configuration["HostFixture:Variable2"]);
    }

    [Fact]
    public async Task TestAppSettings_ComeAfterTheFilesOfTheHost()
    {
        await using var fixture = await new ConfigurableHostFixture { Files = [new() { Filename = "extra.json" }] }.StartAsync();

        Assert.Equal("from-extra", fixture.Configuration!["Marker"]);
    }

    /// <summary>Fixtures usually list it. It must not end up behind the file for the environment.</summary>
    [Theory]
    [InlineData("appsettings.json")]
    [InlineData("./appsettings.json")]
    public async Task TestAppSettings_NamingAFileOfTheHost_KeepItsPlace(string fileName)
    {
        await using var fixture = await new ConfigurableHostFixture { Files = [new() { Filename = fileName }] }.StartAsync();

        Assert.Equal("from-appsettings.Development", fixture.Configuration!["Marker"]);
        Assert.Single(JsonSources(fixture), source => Path.GetFileName(source.Path) == "appsettings.json");
    }

    [Theory]
    [InlineData("missing.json")]
    [InlineData("appsettings.Unknown.json")]
    public async Task TestAppSettings_RequiredFileIsMissing_Fails(string fileName)
    {
        var fixture = new ConfigurableHostFixture { Environment = "Unknown", Files = [new() { Filename = fileName }] };

        var exception = await Assert.ThrowsAsync<FileNotFoundException>(() => fixture.InitializeAsync().AsTask());

        Assert.Contains(fileName, exception.Message);
        await fixture.DisposeAsync();
    }

    [Fact]
    public async Task FilesInConfigurationBuilder_KeepTheirOwnBasePath()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "own.json"), """{ "Own": "found" }""");
            var fixture = new ConfigurableHostFixture();
            fixture.ConfigurationBuilder.SetBasePath(folder.FullName).AddJsonFile("own.json");

            await using var _ = await fixture.StartAsync();

            Assert.Equal("found", fixture.Configuration!["Own"]);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task UserSecretsOfTheMachine_AreNotLoaded_AndNoFileIsWatched()
    {
        await using var fixture = await ConfigurableHostFixture.StartAsync();

        Assert.DoesNotContain(JsonSources(fixture), source => source.Path == "secrets.json");
        Assert.DoesNotContain(JsonSources(fixture), source => source.ReloadOnChange);
    }

    [Fact]
    public async Task UserSecrets_AreLoaded_IfTheFixtureAsksForThem()
    {
        await using var fixture = await new ConfigurableHostFixture
        {
            Secrets = secrets => secrets.AddUserSecrets(typeof(HostFixtureConfigurationTests).Assembly, optional: true),
        }.StartAsync();

        Assert.Single(JsonSources(fixture), source => source.Path == "secrets.json");
    }

    /// <summary>For example to find out in which vault the secrets are.</summary>
    [Fact]
    public async Task UserSecrets_CanDependOnTheSourcesBeforeThem()
    {
        IConfigurationRoot? earlier = null;
        var fixture = new ConfigurableHostFixture
        {
            Files = [new() { Filename = "extra.json" }],
            Secrets = secrets => earlier = secrets.AddInMemoryCollection([new("Marker2", "from-secret")]).Build(),
        };
        fixture.ConfigurationBuilder.AddInMemoryCollection([new("Builder", "from-builder")]);

        await using var _ = await fixture.StartAsync();

        Assert.Equal("from-extra", earlier!["Marker"]);
        Assert.Equal("from-builder", earlier["Builder"]);
        Assert.Equal("from-secret", fixture.Configuration!["Marker2"]);
        Assert.Single(JsonSources(fixture), source => source.Path == "extra.json");
    }

    private static IEnumerable<JsonConfigurationSource> JsonSources(TestBedFixture fixture)
        => Assert.IsType<ConfigurationManager>(fixture.Configuration).Sources.OfType<JsonConfigurationSource>();

    [Fact]
    public async Task LogsAndLifetime_DoNotReachOutOfTheTest()
    {
        await using var fixture = await ConfigurableHostFixture.StartAsync();

        Assert.IsType<OutputLoggerProvider>(Assert.Single(fixture.GetService<IEnumerable<ILoggerProvider>>()!));
        Assert.DoesNotContain("Console", Assert.Single(fixture.GetService<IEnumerable<IHostLifetime>>()!).GetType().Name);
    }

    [Fact]
    public async Task LoggingProvidersAndLifetime_OfTheUser_AreKept()
    {
        await using var fixture = await new ConfigurableHostFixture
        {
            Builder = builder =>
            {
                builder.Logging.AddProvider(new NilLoggerProvider());
                builder.Services.Replace(ServiceDescriptor.Singleton<IHostLifetime, OwnLifetime>());
            },
        }.StartAsync();

        Assert.Equal(
            [typeof(NilLoggerProvider), typeof(OutputLoggerProvider)],
            fixture.GetService<IEnumerable<ILoggerProvider>>()!.Select(provider => provider.GetType()));
        Assert.IsType<OwnLifetime>(fixture.GetService<IHostLifetime>());
    }

    [Fact]
    public async Task AddServices_ReplacesWhatConfigureHostRegisters()
    {
        await using var fixture = await new ConfigurableHostFixture
        {
            Builder = builder => builder.Services.AddSingleton<IGreeter, Greeter>(),
            Services = services => services.AddSingleton<IGreeter, OtherGreeter>(),
        }.StartAsync();

        Assert.IsType<OtherGreeter>(fixture.GetService<IGreeter>());
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public async Task Validation_FollowsTheEnvironment(string environment, bool validates)
    {
        await using var fixture = await new ConfigurableHostFixture
        {
            Environment = environment,
            Services = services => services.AddScoped<DisposableService>(),
        }.StartAsync();

        if (validates)
        {
            Assert.Throws<InvalidOperationException>(() => fixture.GetService<DisposableService>());
        }
        else
        {
            Assert.NotNull(fixture.GetService<DisposableService>());
        }
        Assert.NotNull(fixture.GetScopedService<DisposableService>(TestContext.Current.TestOutputHelper!));
    }

    [Fact]
    public async Task ServiceProviderOptions_OfTheFixture_ReplaceThoseOfTheHost()
    {
        await using var fixture = await new ConfigurableHostFixture
        {
            Options = new(),
            Services = services => services.AddScoped<DisposableService>().AddTransient<ServiceWithMissingDependency>(),
        }.StartAsync();

        Assert.NotNull(fixture.GetService<DisposableService>());
    }

    [Fact]
    public async Task MissingDependency_FailsTheInitialization_InDevelopment()
    {
        await using var fixture = new ConfigurableHostFixture { Services = services => services.AddTransient<ServiceWithMissingDependency>() };

        var exception = await Assert.ThrowsAsync<AggregateException>(() => fixture.InitializeAsync().AsTask());

        Assert.Contains(nameof(UnregisteredService), exception.Message);
    }

    [Fact]
    public async Task OtherContainer_FailsWithAClearError_AndIsDisposed()
    {
        var factory = new OtherContainerFactory();
        await using var fixture = new ConfigurableHostFixture { Builder = builder => builder.ConfigureContainer(factory) };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.InitializeAsync().AsTask());

        Assert.Contains($"{nameof(ConfigurableHostFixture)} cannot use the container", exception.Message);
        Assert.Contains(nameof(OtherContainer), exception.Message);
        Assert.True(factory.Container!.IsDisposed);
    }

    private sealed class OwnLifetime : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class OtherContainerFactory : IServiceProviderFactory<IServiceCollection>
    {
        public OtherContainer? Container { get; private set; }

        public IServiceCollection CreateBuilder(IServiceCollection services) => services;

        public IServiceProvider CreateServiceProvider(IServiceCollection containerBuilder)
            => Container = new(containerBuilder.BuildServiceProvider());
    }

    private sealed class OtherContainer(ServiceProvider inner) : IServiceProvider, IDisposable
    {
        public bool IsDisposed { get; private set; }

        public object? GetService(Type serviceType) => inner.GetService(serviceType);

        public void Dispose()
        {
            IsDisposed = true;
            inner.Dispose();
        }
    }
}
