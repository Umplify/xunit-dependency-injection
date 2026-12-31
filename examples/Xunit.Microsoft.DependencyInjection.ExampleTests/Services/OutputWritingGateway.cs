namespace Xunit.Microsoft.DependencyInjection.ExampleTests.Services;

/// <summary>An application service that writes diagnostics to the output of the test that is running.</summary>
public class OutputWritingGateway(ITestContextAccessor testContextAccessor)
{
    public void Charge(string orderId)
        => testContextAccessor.Current.TestOutputHelper?.WriteLine($"charging {orderId}");
}
