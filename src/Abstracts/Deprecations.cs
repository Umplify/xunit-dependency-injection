namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// What the <see cref="ObsoleteAttribute"/>s of this library say. They have an ID of their own, so that users can silence
/// them, or turn them into errors, without affecting other obsolete APIs. DIAGNOSTICS.md describes it.
/// </summary>
internal static class Deprecations
{
	public const string DiagnosticId = "XUDI0001";

	// Not with {0}: the ID is upper case, and the anchor, which is case-sensitive, is not.
	public const string UrlFormat = "https://umplify.github.io/xunit-dependency-injection/DIAGNOSTICS.html#xudi0001";

	private const string WithoutOutputHelper =
		"without an output helper. Logs go to the output of the running test anyway. This overload is planned to be removed in 13.0.";

	public const string GetServiceProvider = $"Use GetServiceProvider() {WithoutOutputHelper}";

	public const string GetService = $"Use GetService<T>() {WithoutOutputHelper}";

	public const string GetKeyedService = $"Use GetKeyedService<T>(key) {WithoutOutputHelper}";

	public const string GetScopedService = $"Use GetScopedService<T>() {WithoutOutputHelper}";

	public const string GetAsyncScope = $"Use GetAsyncScope() {WithoutOutputHelper}";

	public const string TestBedFactoryFixture =
		"Derive the fixture from TestBedFixture, and replace CreateTestInstance<T>(...) with " +
		"ActivatorUtilities.CreateInstance<T>(scope.ServiceProvider, ...), where scope comes from GetAsyncScope(). " +
		$"{ActivatorUtilitiesNeeds} This class is planned to be removed in 13.0.";

	/// <summary>What to change in a class so that the replacement for <c>CreateTestInstance</c> creates the same object.</summary>
	public const string ActivatorUtilitiesNeeds =
		"That needs a public constructor, [FromKeyedServices] instead of [FromKeyedService], and the output helper and the " +
		"fixture as arguments if the constructor takes them.";
}
