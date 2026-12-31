using System.Reflection;
using Xunit.Sdk;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>
/// Checks which data methods <see cref="ServiceDataAttribute"/> accepts and what it passes to them. This assembly does
/// not turn constructor injection on, so none of this needs it.
/// </summary>
public class ServiceDataTests
{
    [Theory]
    [InlineData(nameof(ReturnTypes.Arrays))]
    [InlineData(nameof(ReturnTypes.TheoryDataRows))]
    [InlineData(nameof(ReturnTypes.UntypedRows))]
    [InlineData(nameof(ReturnTypes.TheoryDataOfT))]
    [InlineData(nameof(ReturnTypes.ValueTuples))]
    [InlineData(nameof(ReturnTypes.ReferenceTuples))]
    [InlineData(nameof(ReturnTypes.TaskOfArray))]
    [InlineData(nameof(ReturnTypes.TaskThatWaits))]
    [InlineData(nameof(ReturnTypes.ValueTaskThatWaits))]
    [InlineData(nameof(ReturnTypes.AsyncArrays))]
    [InlineData(nameof(ReturnTypes.AsyncValueTuples))]
    [InlineData(nameof(ReturnTypes.TaskOfAsyncRows))]
    [InlineData(nameof(ReturnTypes.ValueTaskOfAsyncRows))]
    [InlineData(nameof(ReturnTypes.Object))]
    [InlineData(nameof(ReturnTypes.WithNullRows))]
    [InlineData("NotPublic")]
    public async Task ReturnType_IsAccepted(string method)
    {
        var rows = await ReadAsync(typeof(ReturnTypes), method);

        Assert.Equal([[1, "one"], [2, "two"]], rows);
    }

    internal class ReturnTypes : HasATheory, IClassFixture<ServicesFixture>
    {
        public static IEnumerable<object[]> Arrays(IGreeter _) => [[1, "one"], [2, "two"]];
        public static IEnumerable<TheoryDataRow<int, string>> TheoryDataRows(IGreeter _) => [new(1, "one"), new(2, "two")];
        public static IEnumerable<ITheoryDataRow> UntypedRows(IGreeter _) => [new TheoryDataRow(1, "one"), new TheoryDataRow(2, "two")];
        public static TheoryData<int, string> TheoryDataOfT(IGreeter _) => new() { { 1, "one" }, { 2, "two" } };
        public static IEnumerable<(int, string)> ValueTuples(IGreeter _) => [(1, "one"), (2, "two")];
        public static List<Tuple<int, string>> ReferenceTuples(IGreeter _) => [new(1, "one"), new(2, "two")];
        public static Task<object[][]> TaskOfArray(IGreeter _) => Task.FromResult<object[][]>([[1, "one"], [2, "two"]]);

        public static async Task<IEnumerable<(int, string)>> TaskThatWaits(IGreeter _)
        {
            await Task.Yield();
            return [(1, "one"), (2, "two")];
        }

        public static async ValueTask<TheoryData<int, string>> ValueTaskThatWaits(IGreeter service)
        {
            await Task.Yield();
            return TheoryDataOfT(service);
        }

        public static async IAsyncEnumerable<object[]> AsyncArrays(IGreeter _)
        {
            yield return [1, "one"];
            await Task.Yield();
            yield return [2, "two"];
        }

        public static async IAsyncEnumerable<(int, string)> AsyncValueTuples(IGreeter _)
        {
            yield return (1, "one");
            await Task.Yield();
            yield return (2, "two");
        }

        public static Task<IAsyncEnumerable<object[]>> TaskOfAsyncRows(IGreeter service) => Task.FromResult(AsyncArrays(service));
        public static ValueTask<IAsyncEnumerable<(int, string)>> ValueTaskOfAsyncRows(IGreeter service) => new(AsyncValueTuples(service));
        public static object Object(IGreeter service) => Arrays(service);
        public static IEnumerable<object[]?> WithNullRows(IGreeter _) => [[1, "one"], null, [2, "two"]];
        private static IEnumerable<object[]> NotPublic(IGreeter service) => Arrays(service);
    }

    [Theory]
    [InlineData(typeof(Derived), "FromBase", "FromBase")]
    [InlineData(typeof(Derived), "Hidden", "Hidden of Derived")]
    [InlineData(typeof(Base), "Hidden", "Hidden of Base")]
    public async Task DataMethod_CanBeInherited(Type testClass, string method, string row)
        => Assert.Equal([[row]], await ReadAsync(testClass, method));

    internal class Base : HasATheory, IClassFixture<ServicesFixture>
    {
        public static IEnumerable<object[]> FromBase(IGreeter _) => [["FromBase"]];
        public static IEnumerable<object[]> Hidden(IGreeter _) => [["Hidden of Base"]];
    }

    internal class Derived : Base
    {
        public static new IEnumerable<object[]> Hidden(IGreeter _) => [["Hidden of Derived"]];
    }

    [Theory]
    [MemberData(nameof(ArgumentCases))]
    public async Task Arguments_AreForTheFirstParameters(string method, object?[] arguments, object?[] row)
        => Assert.Equal([row], await ReadAsync(typeof(TakesArguments), method, arguments));

    public static IEnumerable<TheoryDataRow<string, object?[], object?[]>> ArgumentCases()
        =>
        [
            new(nameof(TakesArguments.Mixed), [5, "text"], [5, "text", nameof(Greeter)]),
            new(nameof(TakesArguments.Mixed), [5, null], [5, null, nameof(Greeter)]),
            new(nameof(TakesArguments.Overloaded), [1], ["int"]),
            new(nameof(TakesArguments.Overloaded), ["1"], ["string"]),
        ];

    internal class TakesArguments : HasATheory, IClassFixture<ServicesFixture>
    {
        public static IEnumerable<object?[]> Mixed(int number, string? text, IGreeter greeter) => [[number, text, greeter.GetType().Name]];
        public static IEnumerable<object?[]> Overloaded(int number, IGreeter greeter) => [["int"]];
        public static IEnumerable<object?[]> Overloaded(string text, IGreeter greeter) => [["string"]];
    }

    [Fact]
    public void Null_IsOneArgument()
        => Assert.Equal([null], new ServiceDataAttribute("Rows", null).Arguments);

    [Fact]
    public async Task Parameters_GetWhatConstructorParametersGet()
    {
        var row = Assert.Single(await ReadAsync(typeof(ParameterKinds), nameof(ParameterKinds.Rows)));

        Assert.Equal([true, true, true, true, true, true, true, true], row);
    }

    internal class ParameterKinds : HasATheory, IClassFixture<ServicesFixture>
    {
        public static IEnumerable<object[]> Rows(
            ServicesFixture fixture,
            IServiceProvider services,
            IEnumerable<IGreeter> all,
            [FromKeyedServices("other")] IGreeter keyed,
            [FromKeyedService("first")] IGreeter keyedToo,
            UnregisteredService? optional = null,
            int number = 7,
            DayOfWeek? day = DayOfWeek.Friday)
            =>
            [[
                fixture.GetService<IGreeter>() == all.Single(),
                services.GetService<IGreeter>() == all.Single(),
                keyed is OtherGreeter,
                keyedToo is Greeter,
                optional is null,
                number == 7,
                day == DayOfWeek.Friday,
                TestContext.Current.TestClass is not null,
            ]];
    }

    [Fact]
    public async Task MethodWithoutServices_NeedsNoFixture()
        => Assert.Equal([[3]], await ReadAsync(typeof(HasNoFixture), nameof(HasNoFixture.NeedsNothing), 3));

    internal class HasNoFixture : HasATheory
    {
        public static IEnumerable<object[]> NeedsNothing(int number, UnregisteredService? service = null) => service is null ? [[number]] : [];
        public static IEnumerable<object[]> NeedsAService(IGreeter greeter) => [[greeter]];
    }

    [Theory]
    [MemberData(nameof(ErrorCases))]
    public async Task Error_NamesWhatIsWrong(Type testClass, string method, object?[] arguments, string message)
    {
        DataUnderTest.Attribute.Value = new(method, arguments);

        var run = await InnerTestRun.RunAsync(testClass);

        Assert.StartsWith(message, Assert.IsType<ITestFailed>(Assert.Single(run.Results), exactMatch: false).Messages[0]);
    }

    public static IEnumerable<TheoryDataRow<Type, string, object?[], string>> ErrorCases()
        =>
        [
            new(typeof(Wrong), "Rwos", [], "[ServiceData] on Wrong.Theory: Wrong has no method named 'Rwos'. Use nameof to refer to the data method."),
            new(typeof(Wrong), "NotStatic", [], "[ServiceData] on Wrong.Theory: the data method Wrong.NotStatic must be static."),
            new(typeof(Wrong), "Generic", [], "[ServiceData] on Wrong.Theory: the data method Wrong.Generic must not be generic."),
            new(typeof(Wrong), "Ambiguous", [], "[ServiceData] on Wrong.Theory: Wrong has 2 static methods named Ambiguous that take the given arguments ()."),
            new(typeof(Wrong), "TakesAnInt", ["text"], "[ServiceData] on Wrong.Theory: the data method Wrong.TakesAnInt does not take the given arguments (String)."),
            new(typeof(Wrong), "TakesAnInt", [null], "[ServiceData] on Wrong.Theory: the data method Wrong.TakesAnInt does not take the given arguments (null)."),
            new(typeof(Wrong), "TakesAnInt", [1, 2], "[ServiceData] on Wrong.Theory: the data method Wrong.TakesAnInt does not take the given arguments (Int32, Int32)."),
            new(typeof(Wrong), "ReturnsNull", [], "The data method Wrong.ReturnsNull returned null."),
            new(typeof(Wrong), "ReturnsNothing", [], "The data method Wrong.ReturnsNothing returned null."),
            new(typeof(Wrong), "ReturnsATask", [], "The data method Wrong.ReturnsATask must return a sequence of rows"),
            new(typeof(Wrong), "ReturnsANumber", [], "The data method Wrong.ReturnsANumber must return a sequence of rows"),
            new(typeof(Wrong), "ReturnsNumbers", [], "The data method Wrong.ReturnsNumbers returned an invalid row. Data row of type 'System.Int32' is not"),
            new(typeof(Wrong), "NeedsUnregistered", [],
                "The data method Wrong.NeedsUnregistered has parameters without a value: UnregisteredService one, IGreeter two. " +
                "ServicesFixture, which supplies Wrong, does not register: UnregisteredService one, IGreeter two (key \"unknown\")."),
            new(typeof(Wrong), "NeedsBroken", [],
                "Cannot inject the parameter ServiceWithMissingDependency broken of the data method Wrong.NeedsBroken: " +
                "resolving it from ServicesFixture failed. Unable to resolve service for type"),
            new(typeof(Wrong), "NeedsAnotherFixture", [],
                "The data method Wrong.NeedsAnotherFixture has parameters without a value: ScopeOffFixture fixture. " +
                "ScopeOffFixture is not declared as a fixture of Wrong. Let the class implement IClassFixture<ScopeOffFixture>"),
            new(typeof(HasNoFixture), "NeedsAService", [],
                "The data method HasNoFixture.NeedsAService has parameters without a value: IGreeter greeter. " +
                "HasNoFixture has no fixture derived from TestBedFixture that could supply services."),
            new(typeof(Wrong), "Throws", [], "Thrown by the method."),
            new(typeof(Wrong), "ThrowsHalfway", [], "Thrown halfway."),
        ];

    internal class Wrong : HasATheory, IClassFixture<ServicesFixture>
    {
        public IEnumerable<object[]> NotStatic(IGreeter greeter) => [[this, greeter]];
        public static IEnumerable<object[]> Generic<T>(T service) where T : notnull => [[service]];
        public static IEnumerable<object[]> Ambiguous() => [];
        public static IEnumerable<object[]> Ambiguous(IGreeter greeter) => [[greeter]];
        public static IEnumerable<object[]> TakesAnInt(int number) => [[number]];
        public static IEnumerable<object[]>? ReturnsNull(IGreeter _) => null;
        public static void ReturnsNothing(IGreeter _) { }
        public static Task ReturnsATask(IGreeter _) => Task.CompletedTask;
        public static int ReturnsANumber(IGreeter _) => 1;
        public static IEnumerable<int> ReturnsNumbers(IGreeter _) => [1];
        public static IEnumerable<object[]> NeedsUnregistered(UnregisteredService one, [FromKeyedServices("unknown")] IGreeter two) => [[one, two]];
        public static IEnumerable<object[]> NeedsBroken(ServiceWithMissingDependency? broken = null) => [[broken!]];
        public static IEnumerable<object[]> NeedsAnotherFixture(ScopeOffFixture fixture) => [[fixture]];
        public static IEnumerable<object[]> Throws(IGreeter _) => throw new InvalidOperationException("Thrown by the method.");

        public static IEnumerable<object[]> ThrowsHalfway(IGreeter _)
        {
            yield return [1];
            throw new InvalidOperationException("Thrown halfway.");
        }
    }

    [Fact]
    public async Task DataMethod_CanSkipTheTheory()
    {
        var run = await InnerTestRun.RunAsync(typeof(SkipsFromTheDataMethod));

        Assert.Equal("Not today.", Assert.IsType<ITestSkipped>(Assert.Single(run.Results), exactMatch: false).Reason);
    }

    internal class SkipsFromTheDataMethod : IClassFixture<ServicesFixture>
    {
        public static IEnumerable<object[]> Rows(IGreeter greeter)
        {
            Assert.Skip("Not today.");
            return [[greeter]];
        }

        [Theory, ServiceData(nameof(Rows))]
        public void Theory(IGreeter greeter) => Assert.Fail($"Ran with {greeter}.");
    }

    [Fact]
    public async Task WorksNextToOtherDataAttributes_AndWithTheirProperties()
    {
        var run = await InnerTestRun.RunAsync(typeof(UsesAttributeProperties));

        Assert.Equal(
            ["Custom(number: 1)", "Custom(number: 1)", "FromTheRow(number: 3)", "Labelled [first]"],
            run.Events.Order());
        Assert.Equal(["Not now.", "Not now."], run.Results.OfType<ITestSkipped>().Select(result => result.Reason));
        Assert.Equal(["Test execution timed out after 50 milliseconds"], run.Results.OfType<ITestFailed>().Select(result => result.Messages[0]));
    }

    internal class UsesAttributeProperties : IClassFixture<ServicesFixture>
    {
        public static IEnumerable<object[]> One(IGreeter _) => [[1]];
        public static IEnumerable<object[]> Two(IGreeter _) => [[1], [2]];
        public static IEnumerable<TheoryDataRow<int>> Three(IGreeter _) => [new(3) { TestDisplayName = "FromTheRow" }];

        [Theory(DisplayName = "Custom")]
        [ServiceData(nameof(One))]
        [ServiceData(nameof(Three))]
        [InlineData(1)]
        public void Mixed(int number)
        {
            Assert.InRange(number, 1, 3);
            InnerTestRun.Current.Record(TestContext.Current.Test!.TestDisplayName);
        }

        [Theory(DisplayName = "Labelled"), ServiceData(nameof(One), Label = "first")]
        public void Labelled(int number)
        {
            Assert.Equal(1, number);
            InnerTestRun.Current.Record(TestContext.Current.Test!.TestDisplayName);
        }

        [Theory, ServiceData(nameof(Two), Skip = "Not now.")]
        public void Skipped(int number) => Assert.Fail($"Ran with {number}.");

#pragma warning disable xUnit1026 // The number is not needed.
#pragma warning disable xUnit1069 // Ending the test after its timeout, while the run goes on, can add errors to the run.
        [Theory, ServiceData(nameof(One), Timeout = 50)]
        public Task TimesOut(int number) => new TaskCompletionSource().Task;
#pragma warning restore xUnit1069
#pragma warning restore xUnit1026
    }

    [Fact]
    public async Task OutsideARun_ErrorSaysSo()
    {
        var method = typeof(ServiceDataTests).GetMethod(nameof(OutsideARun_ErrorSaysSo))!;
        await using var tracker = new DisposalTracker();
        Task<InvalidOperationException> failure;
        // Without the execution context there is no test context either.
        using (ExecutionContext.SuppressFlow())
        {
            failure = Task.Run(
                () => Assert.ThrowsAsync<InvalidOperationException>(async () => await new ServiceDataAttribute("Rows").GetData(method, tracker)),
                CancellationToken.None);
        }
        var exception = await failure;

        Assert.Equal(
            "[ServiceData] on ServiceDataTests.OutsideARun_ErrorSaysSo: the rows can only be read while xUnit.net runs the theory, " +
            "because there are no fixtures before that.", exception.Message);
    }

    /// <summary>Runs the theory of <paramref name="testClass"/> with the rows of the given data method, and returns those.</summary>
    private static async Task<object?[][]> ReadAsync(Type testClass, string method, params object?[] arguments)
    {
        object?[][] rows = [];
        DataUnderTest.Attribute.Value = new(method, arguments);
        DataUnderTest.Rows.Value = read => rows = read;

        var run = await InnerTestRun.RunAsync(testClass);

        Assert.All(run.Results, result => Assert.IsType<ITestPassed>(result, exactMatch: false));
        Assert.Equal(rows.Length, run.Results.Length);
        return rows;
    }

    internal abstract class HasATheory
    {
        [Theory, DataUnderTest]
        public void Theory(params object?[] row) => Assert.NotNull(row);
    }

    /// <summary>Lets the outer test choose the attribute, so that not every case needs a test class.</summary>
    private sealed class DataUnderTest : DataAttribute
    {
        public static readonly AsyncLocal<ServiceDataAttribute?> Attribute = new();
        public static readonly AsyncLocal<Action<object?[][]>?> Rows = new();

        public override bool SupportsDiscoveryEnumeration() => Attribute.Value!.SupportsDiscoveryEnumeration();

        public override async ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(MethodInfo testMethod, DisposalTracker disposalTracker)
        {
            var rows = await Attribute.Value!.GetData(testMethod, disposalTracker);
            Rows.Value?.Invoke([.. rows.Select(row => row.GetData())]);
            return rows;
        }
    }
}
