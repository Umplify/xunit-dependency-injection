using Xunit;

#pragma warning disable XUDI0002 // Constructor injection is a preview, so turning it on takes this one suppression.
[assembly: EnableConstructorInjection]
#pragma warning restore XUDI0002

// Optional: supplies every test class that has no fixture of its own.
[assembly: AssemblyFixture(typeof(TestProjectFixture))]
