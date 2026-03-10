using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RemediationApi.Services;
using Serilog;
using Serilog.Events;

// ---------------------------------------------------------------------------
// Logging — configure Serilog before anything else so startup errors are captured
// ---------------------------------------------------------------------------
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Worker", LogEventLevel.Warning)
    .MinimumLevel.Override("Host", LogEventLevel.Warning)
    .MinimumLevel.Override("System", LogEventLevel.Warning)
    .MinimumLevel.Override("Azure.Core", LogEventLevel.Warning)
    .MinimumLevel.Override("Azure.Storage", LogEventLevel.Warning)
    // Keep our own function logs at Information
    .MinimumLevel.Override("RemediationApi", LogEventLevel.Information)
    .Enrich.FromLogContext()
    .Enrich.WithMachineName()
    .Enrich.WithThreadId()
    .WriteTo.Console(
        outputTemplate:
            "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}{NewLine}"
          + "           {Message:lj}{NewLine}"
          + "{Exception}",
        theme: Serilog.Sinks.SystemConsole.Themes.AnsiConsoleTheme.Code)
    .CreateLogger();

// ---------------------------------------------------------------------------
// Host
// ---------------------------------------------------------------------------
var builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();

builder.Services.AddSingleton<Database>();

builder.Services.AddSerilog();

var host = builder.Build();

// Initialise SQLite schema and seed data before Functions start processing requests.
await host.Services.GetRequiredService<Database>().InitializeAsync();

await host.RunAsync();
