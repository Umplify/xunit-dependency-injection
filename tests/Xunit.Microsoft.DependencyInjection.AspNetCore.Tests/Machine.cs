using System.Runtime.CompilerServices;

namespace Xunit.Microsoft.DependencyInjection.AspNetCore.Tests;

/// <summary>A machine that is set up for something else, so that all tests here show that it does not matter.</summary>
internal static class Machine
{
    [ModuleInitializer]
    internal static void SetUp()
    {
        foreach (var prefix in (string[])["ASPNETCORE_", "DOTNET_"])
        {
            Environment.SetEnvironmentVariable(prefix + "ENVIRONMENT", "Staging");
            Environment.SetEnvironmentVariable(prefix + "CONTENTROOT", Path.GetTempPath());
            Environment.SetEnvironmentVariable(prefix + "URLS", "http://localhost:1");
        }
        Environment.SetEnvironmentVariable("FromVariable", "from-variable");
    }
}
