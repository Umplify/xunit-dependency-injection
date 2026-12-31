namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>A service that <see cref="TestProjectFixture"/> deliberately does not register.</summary>
public interface IUnregisteredService;

/// <summary>
/// From 12.0 <c>[Inject]</c> fails test-class construction if the service cannot be resolved, with a message
/// naming the missing service and the fixture. <c>[Inject(Required = false)]</c> leaves the property null, as in 11.x.
/// </summary>
public class RequiredInjectionTests(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
{
    [Inject]
    private ICalculator Calculator { get; set; } = null!;

    [Inject("Porsche")]
    private ICarMaker Porsche { get; set; } = null!;

    [Fact]
    public void RegisteredServicesAreInjected()
    {
        Assert.NotNull(Calculator);
        Assert.NotNull(Porsche);
    }

    [Fact]
    public void MissingServiceThrowsWithAClearMessage()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => new NeedsUnregisteredService(_fixture));

        Assert.Contains(nameof(IUnregisteredService), exception.Message);
        Assert.Contains(nameof(TestProjectFixture), exception.Message);
        Assert.Contains(nameof(NeedsUnregisteredService.Service), exception.Message);
    }

    [Fact]
    public void MissingKeyedServiceThrows()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => new NeedsUnknownKey(_fixture));

        Assert.Contains("Ferrari", exception.Message);
    }

    /// <summary>
    /// When resolving throws (here: a service whose dependency is not registered), the error is wrapped with the
    /// property and fixture names and kept as the inner exception.
    /// </summary>
    [Fact]
    public void FailingResolutionIsWrapped()
    {
        using var fixture = new BrokenServiceFixture();

        var exception = Assert.Throws<InvalidOperationException>(() => new NeedsBrokenService(fixture));

        Assert.Contains(nameof(NeedsBrokenService.Broken), exception.Message);
        Assert.Contains(nameof(BrokenServiceFixture), exception.Message);
        Assert.IsType<InvalidOperationException>(exception.InnerException);
    }

    [Fact]
    public void OptOut_MissingServiceIsLeftNull()
        => Assert.Null(new OptionalUnregisteredService(_fixture).Service);

    [Fact]
    public void OptOut_ServiceThatFailsToResolveIsLeftNull()
    {
        using var fixture = new BrokenServiceFixture();

        Assert.Null(new OptionalBrokenService(fixture).Broken);
    }

    public class BrokenServiceFixture : TestBedFixture
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services.AddTransient<NeedsMissingDependency>();
    }

    // Not test classes: constructed directly to observe what happens during injection.
    public class NeedsUnregisteredService(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
    {
        [Inject]
        public IUnregisteredService Service { get; set; } = null!;
    }

    public class NeedsUnknownKey(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
    {
        [Inject("Ferrari")]
        internal ICarMaker CarMaker { get; set; } = null!;
    }

    public class NeedsBrokenService(BrokenServiceFixture fixture) : TestBedWithDI<BrokenServiceFixture>(fixture)
    {
        [Inject]
        public NeedsMissingDependency Broken { get; set; } = null!;
    }

    public class OptionalUnregisteredService(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
    {
        [Inject(Required = false)]
        public IUnregisteredService? Service { get; set; }
    }

    public class OptionalBrokenService(BrokenServiceFixture fixture) : TestBedWithDI<BrokenServiceFixture>(fixture)
    {
        [Inject(Required = false)]
        public NeedsMissingDependency? Broken { get; set; }
    }
}
