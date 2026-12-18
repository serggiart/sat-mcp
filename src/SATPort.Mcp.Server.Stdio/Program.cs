using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Application.Parsers;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Infrastructure.FileSystem;
using SATPort.Mcp.Infrastructure.Sat;
using SATPort.Mcp.Infrastructure.Security;

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

// Regla crítica de transporte stdio: stdout se reserva exclusivamente para JSON-RPC 2.0.
// Todo diagnóstico de ILogger se enruta estrictamente a stderr.
builder.Logging.ClearProviders();
builder.Logging.AddConsole(consoleOptions =>
{
    consoleOptions.LogToStandardErrorThreshold = LogLevel.Trace;
});

var securityOptions = new SatPortSecurityOptions();
builder.Configuration.GetSection(SatPortSecurityOptions.SectionName).Bind(securityOptions);

var envAllowed = Environment.GetEnvironmentVariable("SATPORT_ALLOWED_DIRECTORIES");
if (!string.IsNullOrWhiteSpace(envAllowed))
{
    foreach (var rawDir in envAllowed.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        securityOptions.AllowedDirectories.Add(rawDir);
    }
}

var envPseudonymize = Environment.GetEnvironmentVariable("SATPORT_PSEUDONYMIZE");
if (!string.IsNullOrWhiteSpace(envPseudonymize))
{
    var trimmed = envPseudonymize.Trim();
    if (string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(trimmed, "1", StringComparison.Ordinal))
    {
        securityOptions.PseudonymizeSensitiveData = true;
    }
    else if (string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(trimmed, "0", StringComparison.Ordinal))
    {
        securityOptions.PseudonymizeSensitiveData = false;
    }
}

var envSalt = Environment.GetEnvironmentVariable("SATPORT_PSEUDONYMIZATION_SALT");
if (!string.IsNullOrWhiteSpace(envSalt))
{
    securityOptions.PseudonymizationSalt = envSalt;
}

var satConsultaOptions = new SatConsultaOptions();
builder.Configuration.GetSection(SatConsultaOptions.SectionName).Bind(satConsultaOptions);

var envSatEndpoint = Environment.GetEnvironmentVariable("SATPORT_SAT_ENDPOINT");
if (!string.IsNullOrWhiteSpace(envSatEndpoint))
{
    satConsultaOptions.EndpointUrl = envSatEndpoint.Trim();
}

var envCacheTtl = Environment.GetEnvironmentVariable("SATPORT_SAT_CACHE_TTL_MINUTES");
if (int.TryParse(envCacheTtl, out var parsedCacheTtl))
{
    satConsultaOptions.CacheTtlMinutes = parsedCacheTtl;
}

var envMaxConcurrency = Environment.GetEnvironmentVariable("SATPORT_SAT_MAX_CONCURRENCY");
if (int.TryParse(envMaxConcurrency, out var parsedMaxConcurrency))
{
    satConsultaOptions.MaxConcurrentRequests = parsedMaxConcurrency;
}

builder.Services.AddSingleton(securityOptions);
builder.Services.AddSingleton<IDirectoryAccessGuard, AllowedDirectoryGuard>();
builder.Services.AddSingleton<ICfdiFileReader, FileSystemCfdiReader>();
builder.Services.AddSingleton<ICfdiParser, Cfdi40XmlParser>();
builder.Services.AddSingleton<ISatListasNegrasReader, SatListasCsvReader>();
builder.Services.AddSingleton<ISensitiveDataPseudonymizer, HmacSensitiveDataPseudonymizer>();

builder.Services.AddSatConsultaSoapClient(satConsultaOptions);

builder.Services.AddSingleton<AuditarCarpetaCfdiUseCase>();
builder.Services.AddSingleton<ConciliarPpdComplementosUseCase>();
builder.Services.AddSingleton<ValidarCoherenciaFiscalUseCase>();
builder.Services.AddSingleton<CruzarListasSatUseCase>();
builder.Services.AddTransient<VerificarEstatusSatUseCase>();

builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new()
        {
            Name = "SATPort.Mcp",
            Version = "0.3.0"
        };
    })
    .WithStdioServerTransport()
    .WithToolsFromAssembly()
    .WithResourcesFromAssembly()
    .WithPromptsFromAssembly();

await builder.Build().RunAsync();
