using xRetry.v3;

namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>
/// Checks that <see cref="ServiceDataAttribute"/> uses the fixture that also supplies the constructor parameters of the
/// test class, and that it works with the theories of other xUnit.net extensions.
/// </summary>
public class ServiceDataFixtureTests
{
    [Theory]
    [InlineData(typeof(UsesTheAssemblyFixture), typeof(AssemblyLevelFixture))]
    [InlineData(typeof(HasAClassFixture), typeof(ClassLevelFixture))]
    [InlineData(typeof(IsInACollection), typeof(CollectionLevelFixture))]
    [InlineData(typeof(IsInACollectionAndHasAClassFixture), typeof(ClassLevelFixture))]
    [InlineData(typeof(DerivesFromTestBed), typeof(OtherClassLevelFixture))]
    [InlineData(typeof(PassesADerivedFixtureToTestBed), typeof(DerivedClassLevelFixture))]
    [InlineData(typeof(TakesOneOfTwoClassFixtures), typeof(OtherClassLevelFixture))]
    [InlineData(typeof(TakesTheAssemblyFixture), typeof(AssemblyLevelFixture))]
    [InlineData(typeof(TakesAGenericCollectionFixture), typeof(GenericFixture<string>))]
    public async Task RowsAndConstructorParameters_ComeFromTheSameFixture(Type testClass, Type fixture)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        run.AssertPassed();
        Assert.Equal([$"row: {fixture}, constructor: {fixture}"], run.Events);
    }

    /// <summary>The data method of all classes below.</summary>
    private static IEnumerable<object[]> SupplierRow(Supplier supplier) => [[supplier]];

    private static void Record(Supplier row, Supplier constructor)
        => InnerTestRun.Current.Record($"row: {row.Fixture}, constructor: {constructor.Fixture}");

    internal abstract class RecordsTheFixture(Supplier supplier)
    {
        public static IEnumerable<object[]> Rows(Supplier supplier) => SupplierRow(supplier);

        [Theory, ServiceData(nameof(Rows))]
        public void Test(Supplier row) => Record(row, supplier);
    }

    internal class UsesTheAssemblyFixture(Supplier supplier) : RecordsTheFixture(supplier);

    internal class HasAClassFixture(Supplier supplier) : RecordsTheFixture(supplier), IClassFixture<ClassLevelFixture>;

    [Collection(CollectionWithAFixture.Name)]
    internal class IsInACollection(Supplier supplier) : RecordsTheFixture(supplier);

    [Collection(CollectionWithAFixture.Name)]
    internal class IsInACollectionAndHasAClassFixture(Supplier supplier) : HasAClassFixture(supplier);

    internal class DerivesFromTestBed(OtherClassLevelFixture fixture, Supplier supplier)
        : TestBed<OtherClassLevelFixture>(fixture), IClassFixture<ClassLevelFixture>
    {
        public static IEnumerable<object[]> Rows(Supplier supplier) => SupplierRow(supplier);

        [Theory, ServiceData(nameof(Rows))]
        public void Test(Supplier row) => Record(row, supplier);
    }

    internal class PassesADerivedFixtureToTestBed(DerivedClassLevelFixture fixture, Supplier supplier)
        : TestBedWithDI<ClassLevelFixture>(fixture), IClassFixture<DerivedClassLevelFixture>
    {
        public static IEnumerable<object[]> Rows(Supplier supplier) => SupplierRow(supplier);

        [Theory, ServiceData(nameof(Rows))]
        public void Test(Supplier row) => Record(row, supplier);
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

    [Theory]
    [InlineData(typeof(HasTwoClassFixtures), "class", "ClassLevelFixture, OtherClassLevelFixture")]
    [InlineData(typeof(IsInACollectionWithTwoFixtures), "collection", "CollectionLevelFixture, OtherCollectionLevelFixture")]
    public async Task SeveralFixturesAtTheNearestLevel_ErrorSaysHowToChoose(Type testClass, string level, string fixtures)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        run.AssertFailedWith(
            $"The data method {testClass.Name}.Rows has parameters without a value: Supplier supplier. " +
            $"Cannot tell which fixture supplies {testClass.Name}: it has more than one {level} fixture derived from TestBedFixture " +
            $"({fixtures}). To choose one, make it the only one of them that the constructor takes, or derive the class from TestBed<TFixture>.");
    }

    internal class HasTwoClassFixtures : IClassFixture<ClassLevelFixture>, IClassFixture<OtherClassLevelFixture>
    {
        public static IEnumerable<object[]> Rows(Supplier supplier) => SupplierRow(supplier);

        [Theory, ServiceData(nameof(Rows))]
        public void Test(Supplier row) => Assert.Fail($"Ran with {row}.");
    }

    [Collection(CollectionWithTwoFixtures.Name)]
    internal class IsInACollectionWithTwoFixtures
    {
        public static IEnumerable<object[]> Rows(Supplier supplier) => SupplierRow(supplier);

        [Theory, ServiceData(nameof(Rows))]
        public void Test(Supplier row) => Assert.Fail($"Ran with {row}.");
    }

    [Theory]
    [InlineData(typeof(RetriedRows), 3)]
    [InlineData(typeof(RowsOnAUIThread), 2)]
    public async Task TheoriesOfOtherExtensions_ServicesLiveUntilTheTheoryHasFinished(Type testClass, int uses)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        run.AssertPassed(count: 2);
        Assert.Equal(
            ["service 1 created", .. Enumerable.Repeat("test uses service 1", uses), "service 1 released", "fixture disposed"],
            run.Events);
    }

    internal class RetriedRows : IClassFixture<ScopeOffFixture>
    {
        public static IEnumerable<object[]> Rows(RecordedService service) => [[1, service], [2, service]];

        [RetryTheory(3), ServiceData(nameof(Rows))]
        public void Test(int row, RecordedService service)
        {
            service.Use("test");
            Assert.True(row != 1 || InnerTestRun.Current.Events.Length > 2, "The first row passes at the second attempt.");
        }
    }

    internal class RowsOnAUIThread : IClassFixture<ScopeOffFixture>
    {
        public static IEnumerable<object[]> Rows(RecordedService service) => [[1, service], [2, service]];

        [UITheory, ServiceData(nameof(Rows))]
        public void Test(int row, RecordedService service)
        {
            Assert.InRange(row, 1, 2);
            service.Use("test");
        }
    }
}
