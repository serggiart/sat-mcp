using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Application.Parsers;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Infrastructure.FileSystem;
using SATPort.Mcp.Infrastructure.Security;

var builder = Host.CreateApplicationBuilder(args);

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

builder.Services.AddSingleton(securityOptions);
builder.Services.AddSingleton<IDirectoryAccessGuard, AllowedDirectoryGuard>();
builder.Services.AddSingleton<ICfdiFileReader, FileSystemCfdiReader>();
builder.Services.AddSingleton<ICfdiParser, Cfdi40XmlParser>();
builder.Services.AddSingleton<AuditarCarpetaCfdiUseCase>();

builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new()
        {
            Name = "SATPort.Mcp",
            Version = "0.1.0-sprint1"
        };
    })
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
