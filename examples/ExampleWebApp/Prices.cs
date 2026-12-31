namespace ExampleWebApp;

public interface IExchangeRates
{
    decimal GetRate(string currency);
}

/// <summary>Tests must not depend on it, so their fixture replaces it.</summary>
public class CentralBankExchangeRates : IExchangeRates
{
    public decimal GetRate(string currency) => throw new NotSupportedException("The central bank cannot be reached from an example.");
}

public class PriceCalculator(IExchangeRates rates, IConfiguration configuration, ILogger<PriceCalculator> logger)
{
    public decimal Convert(decimal amount, string currency)
    {
        var fee = configuration.GetValue<decimal>("Prices:Fee");
        logger.LogInformation("Converting {Amount} to {Currency} with a fee of {Fee}", amount, currency, fee);
        return amount * rates.GetRate(currency) + fee;
    }
}
