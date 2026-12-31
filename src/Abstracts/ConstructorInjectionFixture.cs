using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// The assembly fixture behind <see cref="EnableConstructorInjectionAttribute"/>. xUnit.net creates it before any test
/// class, which turns constructor injection on.
/// </summary>
/// <remarks>
/// It also releases the scopes of every test in the assembly. <see cref="TestBedFixture"/> does that too, but a derived
/// fixture can replace the notification it relies on. Nobody can replace this one.
/// </remarks>
internal sealed class ConstructorInjectionFixture : INotifyTestLifecycleAsync, INotifyTestCaseLifecycleAsync
{
	public ConstructorInjectionFixture() => TestClassActivator.Install();

	public ValueTask OnTestStartingAsync(IXunitTest test) => default;

	public ValueTask OnTestFinishedAsync(IXunitTest test)
		=> ReleaseAsync(test.TestCase, fixture => fixture.ReleaseTestScopesAsync(test));

	public ValueTask OnTestCaseStartingAsync(IXunitTestCase testCase) => default;

	/// <summary>
	/// Releases what is left if the tests ran without the notification above, as those of Xunit.StaFact do.
	/// </summary>
	public ValueTask OnTestCaseFinishedAsync(IXunitTestCase testCase)
		=> ReleaseAsync(testCase, fixture => fixture.ReleaseTestCaseScopesAsync(testCase));

	private static async ValueTask ReleaseAsync(IXunitTestCase testCase, Func<TestBedFixture, ValueTask> release)
	{
		var fixtures = await TestFixtures.GetAllAsync(testCase.TestClass);
		await Cleanup.RunAllAsync(fixtures.Select(fixture => (Func<ValueTask>)(() => release(fixture))));
	}
}
