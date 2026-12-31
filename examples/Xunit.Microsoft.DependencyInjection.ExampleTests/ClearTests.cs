namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>
/// Override <c>Clear()</c> to clean up what a test has created. It runs once after each test.
/// </summary>
public class ClearTests(TestProjectFixture fixture) : TestBed<TestProjectFixture>(fixture)
{
    private static string? _fileOfTheOtherTest;

    private readonly string _file = Path.GetTempFileName();

    [Fact]
    public void FirstTest() => AssertOnlyTheFileOfThisTestExists();

    [Fact]
    public void SecondTest() => AssertOnlyTheFileOfThisTestExists();

    protected override void Clear() => File.Delete(_file);

    private void AssertOnlyTheFileOfThisTestExists()
    {
        Assert.True(File.Exists(_file));
        Assert.False(File.Exists(_fileOfTheOtherTest));
        _fileOfTheOtherTest = _file;
    }
}
