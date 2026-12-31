using System.Reflection;
using System.Runtime.CompilerServices;

namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests.Fixtures;

/// <summary>A constructor parameter that <see cref="OtherExtensionActivator"/> supplies, and this library cannot.</summary>
public sealed record SuppliedByAnotherExtension(string Name);

/// <summary>
/// Stands for another xUnit.net extension that supplies constructor parameters. It passes everything on to the
/// activator that was installed before it.
/// </summary>
internal sealed class OtherExtensionActivator(ITypeActivator inner, string name) : ITypeActivator
{
    public const string InstalledEarlier = "installed earlier";

    /// <summary>Installed before xUnit.net starts, and therefore before constructor injection is turned on.</summary>
#pragma warning disable CA2255 // That attribute is what an extension would use in a test project.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void InstallEarly() => TypeActivator.Current = new OtherExtensionActivator(TypeActivator.Current, InstalledEarlier);

    public object CreateInstance(
        ConstructorInfo constructor, object?[]? arguments, Func<Type, IReadOnlyCollection<ParameterInfo>, string> missingArgumentMessageFormatter)
    {
        var parameters = constructor.GetParameters();
        var filled = arguments?.Select((argument, index) =>
            argument is Missing && parameters[index].ParameterType == typeof(SuppliedByAnotherExtension)
                ? new SuppliedByAnotherExtension(name)
                : argument);
        return inner.CreateInstance(constructor, filled?.ToArray(), missingArgumentMessageFormatter);
    }
}

/// <summary>Creates everything itself, without the activator that was installed before it.</summary>
internal sealed class ActivatorThatDoesNotChain : ITypeActivator
{
    public object CreateInstance(
        ConstructorInfo constructor, object?[]? arguments, Func<Type, IReadOnlyCollection<ParameterInfo>, string> missingArgumentMessageFormatter)
    {
        ParameterInfo[] missing = [.. constructor.GetParameters().Where((_, index) => arguments![index] is Missing)];
        return missing.Length == 0
            ? constructor.Invoke(arguments)
            : throw new TestPipelineException(missingArgumentMessageFormatter(constructor.ReflectedType!, missing));
    }
}

/// <summary>Lets a test look at what xUnit.net passes to the activator.</summary>
internal sealed class SpyActivator(ITypeActivator inner, Action<ConstructorInfo, object?[]?> onCreating) : ITypeActivator
{
    public object CreateInstance(
        ConstructorInfo constructor, object?[]? arguments, Func<Type, IReadOnlyCollection<ParameterInfo>, string> missingArgumentMessageFormatter)
    {
        onCreating(constructor, arguments);
        return inner.CreateInstance(constructor, arguments, missingArgumentMessageFormatter);
    }
}

/// <summary>
/// For tests that change <see cref="TypeActivator.Current"/>, which applies to the whole process. They must not run
/// at the same time as any other test.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class ChangesTheActivator
{
    public const string Name = "Changes TypeActivator.Current";

    /// <summary>Installs an activator until the result is disposed.</summary>
    internal static IDisposable To(Func<ITypeActivator, ITypeActivator> create)
    {
        var original = TypeActivator.Current;
        TypeActivator.Current = create(original);
        return new Restore(original);
    }

    private sealed class Restore(ITypeActivator original) : IDisposable
    {
        public void Dispose() => TypeActivator.Current = original;
    }
}
