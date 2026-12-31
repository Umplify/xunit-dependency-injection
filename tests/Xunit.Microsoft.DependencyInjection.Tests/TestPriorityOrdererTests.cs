using System.Reflection;
using Xunit.Microsoft.DependencyInjection.TestsOrder;
using Xunit.Sdk;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// Calls <see cref="TestPriorityOrderer"/> directly, through both of its ordering interfaces, with stand-ins
/// for xUnit's test methods and test cases.
/// </summary>
public class TestPriorityOrdererTests
{
    [Fact]
    public void DuplicatePriorities_AreOrderedByName()
        => AssertOrder(
            input: [nameof(Methods.Second_B), nameof(Methods.First_B), nameof(Methods.Second_A), nameof(Methods.First_A)],
            expected: [nameof(Methods.First_A), nameof(Methods.First_B), nameof(Methods.Second_A), nameof(Methods.Second_B)]);

    [Fact]
    public void MissingTestOrder_CountsAsPriorityZero()
        => AssertOrder(
            input: [nameof(Methods.First_A), nameof(Methods.Unordered), nameof(Methods.Negative), nameof(Methods.Zero)],
            expected: [nameof(Methods.Negative), nameof(Methods.Unordered), nameof(Methods.Zero), nameof(Methods.First_A)]);

    [Fact]
    public void AlphabeticalTieBreak_IgnoresCase()
        => AssertOrder(
            input: [nameof(Methods.cherry), nameof(Methods.Banana), nameof(Methods.apple)],
            expected: [nameof(Methods.apple), nameof(Methods.Banana), nameof(Methods.cherry)]);

    [Fact]
    public void CasesOfTheSameMethod_KeepTheirRelativeOrder()
    {
        var first = TestCase(nameof(Methods.First_A));
        var second = TestCase(nameof(Methods.First_A));

        var ordered = new TestPriorityOrderer().OrderTestCases<ITestCase>([second, first]);

        Assert.Equal([second, first], ordered);
    }

    private static void AssertOrder(string[] input, string[] expected)
    {
        var orderer = new TestPriorityOrderer();

        var methods = orderer.OrderTestMethods<ITestMethod>([.. input.Select(TestMethod)]);
        var testCases = orderer.OrderTestCases<ITestCase>([.. input.Select(TestCase)]);

        Assert.Equal(expected, methods.Select(method => method!.MethodName));
        Assert.Equal(expected, testCases.Select(testCase => testCase.TestMethod!.MethodName));
    }

    private static IXunitTestMethod TestMethod(string name)
        => Stub<IXunitTestMethod>(new()
        {
            ["get_Method"] = typeof(Methods).GetMethod(name)!,
            ["get_MethodName"] = name,
        });

    private static IXunitTestCase TestCase(string methodName)
        => Stub<IXunitTestCase>(new() { ["get_TestMethod"] = TestMethod(methodName) });

    private static T Stub<T>(Dictionary<string, object> members)
        where T : class
    {
        var stub = DispatchProxy.Create<T, StubProxy>();
        ((StubProxy)(object)stub).Members = members;
        return stub;
    }

    /// <summary>Implements an interface from a table of member results.</summary>
    public class StubProxy : DispatchProxy
    {
        public Dictionary<string, object> Members { get; set; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            => Members[targetMethod!.Name];
    }

    /// <summary>Carries the attributes the orderer reads. None of these are tests.</summary>
    private static class Methods
    {
        [TestOrder(-1)] public static void Negative() { }

        public static void Unordered() { }

        [TestOrder(0)] public static void Zero() { }

        [TestOrder(1)] public static void First_A() { }

        [TestOrder(1)] public static void First_B() { }

        [TestOrder(2)] public static void Second_A() { }

        [TestOrder(2)] public static void Second_B() { }

        public static void apple() { }

        public static void Banana() { }

        public static void cherry() { }
    }
}
