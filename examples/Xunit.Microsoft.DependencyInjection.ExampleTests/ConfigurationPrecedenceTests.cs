namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>
/// From 12.0 a fixture follows the standard .NET order by default: JSON files, then user secrets, then environment
/// variables. Set <see cref="TestBedFixture.UseStandardConfigurationPrecedence"/> to <see langword="false"/> to get the
/// order of 11.x, in which the JSON files override user secrets.
/// </summary>
public class ConfigurationPrecedenceTests(ConfigurationPrecedenceFixture fixture, LegacyConfigurationPrecedenceFixture legacyFixture)
    : TestBed<ConfigurationPrecedenceFixture>(fixture), IClassFixture<LegacyConfigurationPrecedenceFixture>
{
    [Fact]
    public void ByDefault_UserSecretsOverrideJson()
    {
        _fixture.GetServiceProvider();

        Assert.Equal("from-secrets", _fixture.Configuration![ConfigurationPrecedenceFixture.JsonOrSecretsKey]);
        Assert.Equal("from-env", _fixture.Configuration![ConfigurationPrecedenceFixture.SecretsOrEnvironmentKey]);
    }

    [Fact]
    public void OptOut_JsonOverridesUserSecrets()
    {
        legacyFixture.GetServiceProvider();

        Assert.Equal("from-json", legacyFixture.Configuration![ConfigurationPrecedenceFixture.JsonOrSecretsKey]);
        Assert.Equal("from-env", legacyFixture.Configuration![ConfigurationPrecedenceFixture.SecretsOrEnvironmentKey]);
    }
}
