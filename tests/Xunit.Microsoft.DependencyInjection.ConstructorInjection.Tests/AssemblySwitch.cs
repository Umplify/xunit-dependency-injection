namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests;

internal static class AssemblySwitch
{
    /// <summary>The internal assembly fixture that <see cref="EnableConstructorInjectionAttribute"/> gives to xUnit.net.</summary>
#pragma warning disable XUDI0002 // Constructor injection is a preview.
    public static Type FixtureType { get; } = ((IAssemblyFixtureAttribute)new EnableConstructorInjectionAttribute()).AssemblyFixtureType;
#pragma warning restore XUDI0002
}
