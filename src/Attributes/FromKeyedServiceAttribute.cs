namespace Xunit.Microsoft.DependencyInjection.Attributes;

/// <summary>
/// Attribute to mark parameters that should be resolved as keyed services: constructor parameters in factory injection
/// and in test classes whose assembly has <see cref="EnableConstructorInjectionAttribute"/>, and parameters of the
/// methods that <see cref="ServiceDataAttribute"/> names
/// </summary>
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