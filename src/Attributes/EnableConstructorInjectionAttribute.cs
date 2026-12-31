using System.Diagnostics.CodeAnalysis;
using Xunit.Microsoft.DependencyInjection.Abstracts;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Attributes;

/// <summary>
/// Turns on constructor injection for the test classes of this assembly: constructor parameters that xUnit.net has
/// no value for are resolved from the <see cref="TestBedFixture"/> of the test class.
/// </summary>
/// <remarks>
/// <para>
/// Services come from a scope that belongs to the test and is released after the test class has been disposed. In a
/// test class with injected constructor parameters, <see cref="InjectAttribute"/> properties and the <c>GetService</c>,
/// <c>GetKeyedService</c> and <c>ResolveService</c> helpers of <see cref="TestBedWithDI{TFixture}"/> use that scope too.
/// </para>
/// <para>
/// The fixture is the one the test class names, through its base class or a constructor parameter, otherwise the
/// nearest one: class, then collection, then assembly.
/// </para>
/// <para>Preview: this feature may change in a minor release until it is declared stable.</para>
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
[Experimental("XUDI0002", UrlFormat = "https://umplify.github.io/xunit-dependency-injection/DIAGNOSTICS.html#xudi0002")]
public sealed class EnableConstructorInjectionAttribute : Attribute, IAssemblyFixtureAttribute
{
	// xUnit.net creates this type as an assembly fixture, which is what turns the feature on.
	Type IAssemblyFixtureAttribute.AssemblyFixtureType => typeof(ConstructorInjectionFixture);
}
