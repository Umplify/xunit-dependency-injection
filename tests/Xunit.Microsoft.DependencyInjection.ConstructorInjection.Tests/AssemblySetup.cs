using Xunit;

#pragma warning disable XUDI0002 // Constructor injection is a preview in 11.x.
[assembly: EnableConstructorInjection]
#pragma warning restore XUDI0002
[assembly: AssemblyFixture(typeof(AssemblyLevelFixture))]
