namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests;

internal static class InnerTestRunAssertions
{
    public static void AssertPassed(this InnerTestRun run, int count = 1)
    {
        if (run.Results.OfType<ITestFailed>().FirstOrDefault() is { } failure)
        {
            Assert.Fail(string.Join(Environment.NewLine, ["A test of the inner run failed:", .. failure.Messages, .. failure.StackTraces]));
        }
        Assert.All(run.Results, result => Assert.IsType<ITestPassed>(result, exactMatch: false));
        Assert.Equal(count, run.Results.Length);
    }

    /// <summary>Checks the one message of the only test, which failed.</summary>
    public static void AssertFailedWith(this InnerTestRun run, string message)
        => Assert.Equal([message], run.FailureMessages);
}
