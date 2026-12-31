namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>Checks which fixture supplies the constructor parameters of a test class.</summary>
public class FixtureSelectionTests
{
    [Theory]
    [InlineData(typeof(UsesTheAssemblyFixture), typeof(AssemblyLevelFixture))]
    [InlineData(typeof(HasAClassFixture), typeof(ClassLevelFixture))]
    [InlineData(typeof(InheritsAClassFixture), typeof(ClassLevelFixture))]
    [InlineData(typeof(IsInACollection), typeof(CollectionLevelFixture))]
    [InlineData(typeof(IsInACollectionAndHasAClassFixture), typeof(ClassLevelFixture))]
    [InlineData(typeof(IsInACollectionThatDeclaresAClassFixture), typeof(ClassFixtureOfTheCollection))]
    [InlineData(typeof(HasAClassFixtureOfAnotherKind), typeof(AssemblyLevelFixture))]
    [InlineData(typeof(OuterClass.Nested), typeof(AssemblyLevelFixture))]
    [InlineData(typeof(ClosesAGenericBaseClass), typeof(ClassLevelFixture))]
    public async Task TheNearestFixtureSuppliesTheClass(Type testClass, Type fixture)
        => await AssertSuppliedByAsync(testClass, fixture);

    [Theory]
    [InlineData(typeof(DerivesFromTestBed), typeof(OtherClassLevelFixture))]
    [InlineData(typeof(DerivesFromTestBedWithDI), typeof(OtherClassLevelFixture))]
    [InlineData(typeof(DerivesFromTestBedAndTakesAnotherFixture), typeof(OtherClassLevelFixture))]
    [InlineData(typeof(PassesADerivedFixtureToTestBed), typeof(DerivedClassLevelFixture))]
    [InlineData(typeof(TakesOneOfTwoClassFixtures), typeof(OtherClassLevelFixture))]
    [InlineData(typeof(TakesTheAssemblyFixture), typeof(AssemblyLevelFixture))]
    [InlineData(typeof(TakesAGenericCollectionFixture), typeof(GenericFixture<string>))]
    [InlineData(typeof(TakesFixturesOfTwoLevels), typeof(ClassLevelFixture))]
    public async Task TheFixtureThatTheClassNamesSuppliesIt(Type testClass, Type fixture)
        => await AssertSuppliedByAsync(testClass, fixture);

    private static async Task AssertSuppliedByAsync(Type testClass, Type fixture)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        run.AssertPassed();
        Assert.Equal([fixture.ToString()], run.Events);
    }

    internal abstract class RecordsTheFixture(Supplier supplier)
    {
        [Fact]
        public void Test() => InnerTestRun.Current.Record(supplier.Fixture.ToString());
    }

    internal class UsesTheAssemblyFixture(Supplier supplier) : RecordsTheFixture(supplier);

    internal class HasAClassFixture(Supplier supplier) : RecordsTheFixture(supplier), IClassFixture<ClassLevelFixture>;

    internal class InheritsAClassFixture(Supplier supplier) : HasAClassFixture(supplier);

    [Collection(CollectionWithAFixture.Name)]
    internal class IsInACollection(Supplier supplier) : RecordsTheFixture(supplier);

    [Collection(CollectionWithAFixture.Name)]
    internal class IsInACollectionAndHasAClassFixture(Supplier supplier) : HasAClassFixture(supplier);

    [Collection(CollectionWithBothKinds.Name)]
    internal class IsInACollectionThatDeclaresAClassFixture(Supplier supplier) : RecordsTheFixture(supplier);

    internal class HasAClassFixtureOfAnotherKind(Supplier supplier) : RecordsTheFixture(supplier), IClassFixture<PlainFixture>;

    /// <summary>xUnit.net does not give a nested class the fixtures of the class around it.</summary>
    internal class OuterClass : IClassFixture<ClassLevelFixture>
    {
        internal class Nested(Supplier supplier) : RecordsTheFixture(supplier);
    }

    internal abstract class GenericBaseClass<TService>(TService service, Supplier supplier)
        : RecordsTheFixture(supplier), IClassFixture<ClassLevelFixture>
        where TService : class
    {
        public TService Service { get; } = service;
    }

    internal class ClosesAGenericBaseClass(IGreeter service, Supplier supplier) : GenericBaseClass<IGreeter>(service, supplier);

    internal class DerivesFromTestBed(OtherClassLevelFixture fixture, Supplier supplier)
        : TestBed<OtherClassLevelFixture>(fixture), IClassFixture<ClassLevelFixture>
    {
        [Fact]
        public void Test() => InnerTestRun.Current.Record(supplier.Fixture.ToString());
    }

    internal class DerivesFromTestBedWithDI(OtherClassLevelFixture fixture, Supplier supplier)
        : TestBedWithDI<OtherClassLevelFixture>(fixture), IClassFixture<ClassLevelFixture>
    {
        [Fact]
        public void Test() => InnerTestRun.Current.Record(supplier.Fixture.ToString());
    }

    internal class DerivesFromTestBedAndTakesAnotherFixture(OtherClassLevelFixture fixture, AssemblyLevelFixture other, Supplier supplier)
        : TestBed<OtherClassLevelFixture>(fixture)
    {
        [Fact]
        public void Test()
        {
            Assert.NotNull(other);
            InnerTestRun.Current.Record(supplier.Fixture.ToString());
        }
    }

    /// <summary>The base class resolves from the fixture it is given, so the constructor parameters have to as well.</summary>
    internal class PassesADerivedFixtureToTestBed(DerivedClassLevelFixture fixture, Supplier supplier)
        : TestBedWithDI<ClassLevelFixture>(fixture), IClassFixture<DerivedClassLevelFixture>
    {
        [Inject(Required = true)] private Supplier Property { get; set; } = null!;

        [Fact]
        public void Test()
        {
            Assert.Same(supplier, Property);
            InnerTestRun.Current.Record(supplier.Fixture.ToString());
        }
    }

    internal class TakesOneOfTwoClassFixtures(OtherClassLevelFixture fixture, Supplier supplier)
        : RecordsTheFixture(supplier), IClassFixture<ClassLevelFixture>, IClassFixture<OtherClassLevelFixture>
    {
        public OtherClassLevelFixture Fixture { get; } = fixture;
    }

    [Collection(CollectionWithAFixture.Name)]
    internal class TakesTheAssemblyFixture(AssemblyLevelFixture fixture, Supplier supplier) : RecordsTheFixture(supplier)
    {
        public AssemblyLevelFixture Fixture { get; } = fixture;
    }

    [Collection(CollectionWithAGenericFixture<object>.Name)]
    internal class TakesAGenericCollectionFixture(GenericFixture<string> fixture, Supplier supplier) : RecordsTheFixture(supplier)
    {
        public GenericFixture<string> Fixture { get; } = fixture;
    }

    internal class TakesFixturesOfTwoLevels(AssemblyLevelFixture assembly, ClassLevelFixture @class, Supplier supplier)
        : HasAClassFixture(supplier)
    {
        public (AssemblyLevelFixture, ClassLevelFixture) Fixtures { get; } = (assembly, @class);
    }

    private const string HowToChoose = "To choose one, make it the only one of them that the constructor takes, or derive the class from TestBed<TFixture>.";

    [Theory]
    [InlineData(typeof(HasTwoClassFixtures), "class", "ClassLevelFixture, OtherClassLevelFixture")]
    [InlineData(typeof(TakesBothClassFixtures), "class", "ClassLevelFixture, OtherClassLevelFixture")]
    [InlineData(typeof(IsInACollectionWithTwoFixtures), "collection", "CollectionLevelFixture, OtherCollectionLevelFixture")]
    public async Task SeveralFixturesAtTheNearestLevel_ErrorSaysHowToChoose(Type testClass, string level, string fixtures)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        run.AssertFailedWith(
            "The following constructor parameters did not have matching fixture data: Supplier supplier. " +
            $"Cannot tell which fixture supplies {testClass.Name}: it has more than one {level} fixture derived from TestBedFixture " +
            $"({fixtures}). {HowToChoose}");
    }

    [Fact]
    public async Task SeveralAssemblyFixtures_ErrorSaysHowToChoose()
    {
        var run = await InnerTestRun.RunAsync(
            typeof(UsesTheAssemblyFixture),
            assemblyFixtures: [AssemblySwitch.FixtureType, typeof(AssemblyLevelFixture), typeof(ClassLevelFixture)]);

        run.AssertFailedWith(
            "The following constructor parameters did not have matching fixture data: Supplier supplier. " +
            "Cannot tell which fixture supplies UsesTheAssemblyFixture: it has more than one assembly fixture derived from TestBedFixture " +
            $"(AssemblyLevelFixture, ClassLevelFixture). {HowToChoose}");
    }

    internal class HasTwoClassFixtures(Supplier supplier)
        : RecordsTheFixture(supplier), IClassFixture<ClassLevelFixture>, IClassFixture<OtherClassLevelFixture>;

    internal class TakesBothClassFixtures(ClassLevelFixture one, OtherClassLevelFixture two, Supplier supplier)
        : HasTwoClassFixtures(supplier)
    {
        public (ClassLevelFixture, OtherClassLevelFixture) Fixtures { get; } = (one, two);
    }

    [Collection(CollectionWithTwoFixtures.Name)]
    internal class IsInACollectionWithTwoFixtures(Supplier supplier) : RecordsTheFixture(supplier);

    /// <summary>Such a class can exist, and pass, before constructor injection is turned on.</summary>
    [Fact]
    public async Task SeveralFixtures_OptionalParametersKeepTheirDefault()
    {
        var run = await InnerTestRun.RunAsync(typeof(HasTwoClassFixturesAndAnOptionalParameter));

        run.AssertPassed();
    }

    internal class HasTwoClassFixturesAndAnOptionalParameter(Supplier? supplier = null)
        : IClassFixture<ClassLevelFixture>, IClassFixture<OtherClassLevelFixture>
    {
        [Fact]
        public void Test() => Assert.Null(supplier);
    }

    /// <summary>One class uses one container.</summary>
    [Fact]
    public async Task ServiceThatOnlyAnotherFixtureHas_IsNotInjected()
    {
        var run = await InnerTestRun.RunAsync(typeof(NeedsAServiceOfTheAssemblyFixture));

        run.AssertFailedWith(
            "The following constructor parameters did not have matching fixture data: OnlyInTheAssemblyFixture service. " +
            "ClassLevelFixture, which supplies NeedsAServiceOfTheAssemblyFixture, does not register: OnlyInTheAssemblyFixture service.");
    }

    internal class NeedsAServiceOfTheAssemblyFixture(OnlyInTheAssemblyFixture service) : IClassFixture<ClassLevelFixture>
    {
        [Fact]
        public void Test() => Assert.NotNull(service);
    }
}
