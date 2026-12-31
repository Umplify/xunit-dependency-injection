namespace Xunit.Microsoft.DependencyInjection.Attributes;

/// <summary>
/// Attribute to mark parameters that should be resolved as keyed services: constructor parameters of test classes whose
/// assembly has <see cref="EnableConstructorInjectionAttribute"/>, and parameters of the methods that
/// <see cref="ServiceDataAttribute"/> names
/// </summary>
/// <remarks>
/// The container and <see cref="ActivatorUtilities"/> ignore this attribute and look for a service without a key.
/// For the constructors of other classes, use <see cref="FromKeyedServicesAttribute"/>, which works here too.
/// </remarks>
[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class FromKeyedServiceAttribute : Attribute
{
	/// <summary>
	/// Gets the key for the keyed service
	/// </summary>
	public string Key { get; }

	/// <summary>
	/// Initializes a new instance of the FromKeyedServiceAttribute
	/// </summary>
	/// <param name="key">The key for the keyed service</param>
	public FromKeyedServiceAttribute(string key) => Key = key ?? throw new ArgumentNullException(nameof(key));
}