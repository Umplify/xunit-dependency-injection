namespace HostBuilderTestApp;

/// <summary>WebApplicationFactory calls <see cref="CreateHostBuilder"/> here, and does not run <see cref="Main"/>.</summary>
public class Program
{
    public static void Main(string[] args) => CreateHostBuilder(args).Build().Run();

    public static IHostBuilder CreateHostBuilder(string[] args)
        => Host.CreateDefaultBuilder(args).ConfigureWebHostDefaults(builder => builder
            .ConfigureServices(services => services.AddSingleton<IMessage>(new Message("from the application")))
            .Configure(app => app.Run(context => context.Response.WriteAsync(context.RequestServices.GetRequiredService<IMessage>().Text))));
}

public interface IMessage
{
    string Text { get; }
}

public sealed record Message(string Text) : IMessage;
