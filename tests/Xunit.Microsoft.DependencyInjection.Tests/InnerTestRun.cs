using System.Collections.Concurrent;
using System.Reflection;
using Xunit.Runner.Common;
using Xunit.Sdk;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// Runs a test class through xUnit.net's own pipeline from within a test. This lets a test check what happens
/// around tests that fail, or that run with <see cref="ParallelMode.All"/>, without affecting the real run.
/// </summary>
/// <remarks>
/// Classes meant for an inner run are not public, so xUnit.net does not discover them on its own.
/// </remarks>
internal sealed class InnerTestRun
{
    private static readonly AsyncLocal<InnerTestRun?> _current = new();

    private readonly ConcurrentQueue<string> _events = [];
    private readonly ConcurrentQueue<ITestResultMessage> _results = [];
    private readonly ConcurrentQueue<string> _errors = [];
    private int _services;

    /// <summary>The inner run that the calling code is part of.</summary>
    public static InnerTestRun Current => _current.Value ?? throw new InvalidOperationException("Not in an inner test run.");

    /// <summary>What the test class, its fixture and their services recorded, in order.</summary>
    public string[] Events => [.. _events];

    /// <summary>The outcome of each test.</summary>
    public ITestResultMessage[] Results => [.. _results];

    /// <summary>The messages of the exceptions that made the only test of the run fail.</summary>
    public string[] FailureMessages => Assert.IsType<ITestFailed>(Assert.Single(_results), exactMatch: false).Messages;

    public void Record(string message) => _events.Enqueue(message);

    public int NextServiceNumber() => Interlocked.Increment(ref _services);

    /// <summary>Runs the tests of one class.</summary>
    /// <param name="testClass">The class.</param>
    /// <param name="parallelMode">Whether the tests of the class run in parallel.</param>
    /// <param name="assemblyFixtures">The assembly fixtures, or <see langword="null"/> for those of this assembly.</param>
    public static async Task<InnerTestRun> RunAsync(
        Type testClass, ParallelMode parallelMode = ParallelMode.Collections, Type[]? assemblyFixtures = null)
    {
        var run = new InnerTestRun();
        _current.Value = run;

        IXunitTestAssembly assembly = assemblyFixtures is null
            ? new XunitTestAssembly(Assembly.GetExecutingAssembly(), configFilePath: null)
            : new AssemblyWithOtherFixtures(assemblyFixtures);
        var configuration = new TestAssemblyConfiguration
        {
            MaxParallelThreads = 16,
            ParallelMode = parallelMode,
            PreEnumerateTheories = true,
        };
        var cancellationToken = TestContext.Current.CancellationToken;

        List<IXunitTestCase> testCases = [];
        await new XunitTestFrameworkDiscoverer(assembly).Find(
            testCase =>
            {
                testCases.Add((IXunitTestCase)testCase);
                return new(true);
            },
            TestFrameworkOptions.ForDiscovery(configuration), [testClass], cancellationToken);
        await new XunitTestFrameworkExecutor(assembly).RunTestCases(
            testCases, new Sink(run), TestFrameworkOptions.ForExecution(configuration), cancellationToken);

        Assert.Empty(run._errors);
        return run;
    }

#pragma warning disable xUnit3001 // An inner run does not serialize anything.
    private sealed class AssemblyWithOtherFixtures(Type[] assemblyFixtures)
        : XunitTestAssembly(Assembly.GetExecutingAssembly(), configFilePath: null), IXunitTestAssembly
    {
        IReadOnlyCollection<Type> IXunitTestAssembly.AssemblyFixtureTypes => assemblyFixtures;
    }
#pragma warning restore xUnit3001

    private sealed class Sink(InnerTestRun run) : IMessageSink
    {
        public bool OnMessage(IMessageSinkMessage message)
        {
            if (message is ITestPassed or ITestFailed or ITestSkipped)
            {
                run._results.Enqueue((ITestResultMessage)message);
            }
            else if (message is IErrorMetadata error)
            {
                // Something failed outside a test, for example the disposal of a fixture.
                run._errors.Enqueue(string.Join(Environment.NewLine, error.Messages));
            }
            return true;
        }
    }
}
