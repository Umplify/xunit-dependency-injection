using ExampleWebApp;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<IExchangeRates, CentralBankExchangeRates>();
builder.Services.AddScoped<PriceCalculator>();

var app = builder.Build();
app.MapGet("/prices/{currency}", (string currency, decimal amount, PriceCalculator calculator) => calculator.Convert(amount, currency));
app.Run();
