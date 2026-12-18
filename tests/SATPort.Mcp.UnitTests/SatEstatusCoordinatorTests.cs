using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Application.Parsers;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Domain.Models;
using SATPort.Mcp.Infrastructure.FileSystem;
using SATPort.Mcp.Infrastructure.Sat;
using SATPort.Mcp.Infrastructure.Security;

namespace SATPort.Mcp.UnitTests;

public sealed class SatEstatusCoordinatorTests : IDisposable
{
    private const string Uuid1 = "11111111-1111-4111-8111-111111111111";
    private const string Uuid2 = "22222222-2222-4222-8222-222222222222";
    private readonly string _tempDir;

    public SatEstatusCoordinatorTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"satport-coord-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task Coordinator_CacheHitMissYExpiracionPorTimeProvider_RespetaTtlYClaveCompleta()
    {
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        using var coordinator = new SatEstatusCoordinator(
            new SatConsultaOptions { CacheTtlMinutes = 30, MaxConcurrentRequests = 4 },
            fakeTime);

        var client = new StubSatClient((_, _, _, _, _, _) => Task.FromResult(MakeSuccessResult(Uuid1, "EKU9003173C9", "URE180429TM6", 1160.00m)));

        var r1 = await coordinator.ConsultarConControlAsync(Uuid1, "eku9003173c9", "ure180429tm6", 1160.00m, "?re=...", client);
        Assert.False(r1.DesdeCache);
        Assert.Equal(1, client.CallCount);

        // Hit dentro del TTL (+29 min) con distinta capitalización
        fakeTime.Advance(TimeSpan.FromMinutes(29));
        var r2 = await coordinator.ConsultarConControlAsync(Uuid1.ToLowerInvariant(), "EKU9003173C9", "URE180429TM6", 1160.00m, "?re=...", client);
        Assert.True(r2.DesdeCache);
        Assert.Equal(1, client.CallCount);

        // Distinto RfcReceptor o distinto Total => miss (sin colisión de caché)
        var rDiffRfc = await coordinator.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "AAA010101AAA", 1160.00m, "?re=...", client);
        Assert.False(rDiffRfc.DesdeCache);
        Assert.Equal(2, client.CallCount);

        var rDiffTotal = await coordinator.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 1160.01m, "?re=...", client);
        Assert.False(rDiffTotal.DesdeCache);
        Assert.Equal(3, client.CallCount);

        // Expiración exacta al cruzar +30 min (ahora en +31 min respecto a t0)
        fakeTime.Advance(TimeSpan.FromMinutes(2));
        var rExpired = await coordinator.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 1160.00m, "?re=...", client);
        Assert.False(rExpired.DesdeCache);
        Assert.Equal(4, client.CallCount);
    }

    [Fact]
    public async Task Coordinator_NoCacheaConsultasFallidas_NiCuandoTtlEsCeroONegativo()
    {
        var fakeTime = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var coordinator = new SatEstatusCoordinator(
            new SatConsultaOptions { CacheTtlMinutes = 30 },
            fakeTime);

        var attempt = 0;
        var client = new StubSatClient((uuid, emisor, receptor, total, _, _) =>
        {
            var n = Interlocked.Increment(ref attempt);
            return Task.FromResult(n == 1
                ? new EstatusSatResultado(uuid, emisor, receptor, total, "?re=...", null, "Error", null, null, null, null, false, false, false, "HTTP 503", fakeTime.GetUtcNow())
                : MakeSuccessResult(uuid, emisor, receptor, total));
        });

        var fail = await coordinator.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 100m, "?re=...", client);
        Assert.False(fail.ConsultaExitosa);
        Assert.False(fail.DesdeCache);

        // La falla no se cacheó; segunda llamada sí consulta al cliente y ahora cachea el éxito
        var ok = await coordinator.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 100m, "?re=...", client);
        Assert.True(ok.ConsultaExitosa);
        Assert.False(ok.DesdeCache);
        Assert.Equal(2, client.CallCount);

        var cached = await coordinator.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 100m, "?re=...", client);
        Assert.True(cached.DesdeCache);
        Assert.Equal(2, client.CallCount);

        // CacheTtlMinutes <= 0 deshabilita caché completamente
        using var noCache0 = new SatEstatusCoordinator(new SatConsultaOptions { CacheTtlMinutes = 0 }, fakeTime);
        using var noCacheNeg = new SatEstatusCoordinator(new SatConsultaOptions { CacheTtlMinutes = -5 }, fakeTime);
        var alwaysOk = new StubSatClient((uuid, emisor, receptor, total, _, _) =>
            Task.FromResult(MakeSuccessResult(uuid, emisor, receptor, total)));

        _ = await noCache0.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 100m, "?re=...", alwaysOk);
        var second0 = await noCache0.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 100m, "?re=...", alwaysOk);
        Assert.False(second0.DesdeCache);
        Assert.Equal(2, alwaysOk.CallCount);

        _ = await noCacheNeg.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 100m, "?re=...", alwaysOk);
        var secondNeg = await noCacheNeg.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 100m, "?re=...", alwaysOk);
        Assert.False(secondNeg.DesdeCache);
        Assert.Equal(4, alwaysOk.CallCount);
    }

    [Fact]
    public async Task Coordinator_SingleFlightCoalescing_EjecutaUnaSolaConsultaParaLlamadasConcurrentesIdenticas()
    {
        using var coordinator = new SatEstatusCoordinator(new SatConsultaOptions { CacheTtlMinutes = 30, MaxConcurrentRequests = 4 });
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var client = new StubSatClient(async (uuid, emisor, receptor, total, _, _) =>
        {
            entered.TrySetResult();
            await release.Task;
            return MakeSuccessResult(uuid, emisor, receptor, total);
        });

        var tasks = Enumerable.Range(0, 5)
            .Select(_ => coordinator.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 500.00m, "?re=...", client))
            .ToArray();

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        release.TrySetResult();

        var results = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, client.CallCount);
        Assert.All(results, static r => Assert.True(r.ConsultaExitosa));

        var after = await coordinator.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 500.00m, "?re=...", client);
        Assert.True(after.DesdeCache);
        Assert.Equal(1, client.CallCount);
    }

    [Fact]
    public async Task Coordinator_SemaphoreSlim_LimitaConcurrenciaMaximaAMaxConcurrentRequests()
    {
        const int maxConcurrency = 2;
        using var coordinator = new SatEstatusCoordinator(new SatConsultaOptions
        {
            CacheTtlMinutes = 30,
            MaxConcurrentRequests = maxConcurrency
        });

        var active = 0;
        var maxObserved = 0;
        var twoEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var client = new StubSatClient(async (uuid, emisor, receptor, total, _, _) =>
        {
            var current = Interlocked.Increment(ref active);
            UpdateMax(ref maxObserved, current);
            if (current == maxConcurrency)
            {
                twoEntered.TrySetResult();
            }

            await releaseGate.Task;
            Interlocked.Decrement(ref active);
            return MakeSuccessResult(uuid, emisor, receptor, total);
        });

        var tasks = Enumerable.Range(1, 6)
            .Select(i => coordinator.ConsultarConControlAsync(
                $"00000000-0000-4000-8000-{i:D12}",
                "EKU9003173C9",
                "URE180429TM6",
                100m + i,
                "?re=...",
                client))
            .ToArray();

        await twoEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(30);
        Assert.Equal(maxConcurrency, Volatile.Read(ref maxObserved));

        releaseGate.TrySetResult();
        var results = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(6, results.Length);
        Assert.Equal(6, client.CallCount);
        Assert.Equal(maxConcurrency, maxObserved);
    }

    [Fact]
    public async Task Coordinator_MaxCacheEntries_EvictaEntradasExpiradasOMasAntiguas()
    {
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        using var coordinator = new SatEstatusCoordinator(
            new SatConsultaOptions { CacheTtlMinutes = 30, MaxCacheEntries = 2 },
            fakeTime);

        var client = new StubSatClient((uuid, emisor, receptor, total, _, _) =>
            Task.FromResult(MakeSuccessResult(uuid, emisor, receptor, total)));

        await coordinator.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 100m, "?re=...", client);
        await coordinator.ConsultarConControlAsync(Uuid2, "EKU9003173C9", "URE180429TM6", 200m, "?re=...", client);
        await coordinator.ConsultarConControlAsync("33333333-3333-4333-8333-333333333333", "EKU9003173C9", "URE180429TM6", 300m, "?re=...", client);

        Assert.Equal(3, client.CallCount);

        // El 3er registro permanece en caché; el 1ro fue evictado
        var third = await coordinator.ConsultarConControlAsync("33333333-3333-4333-8333-333333333333", "EKU9003173C9", "URE180429TM6", 300m, "?re=...", client);
        Assert.True(third.DesdeCache);

        var firstAgain = await coordinator.ConsultarConControlAsync(Uuid1, "EKU9003173C9", "URE180429TM6", 100m, "?re=...", client);
        Assert.False(firstAgain.DesdeCache);
    }

    [Fact]
    public async Task EjecutarLoteAsync_DeduplicaRegistraInvalidosSinAbortarYReutilizaCache()
    {
        var xmlValido1 = BuildMinimalCfdi(Uuid1, "EKU9003173C9", "URE180429TM6", "1160.00");
        var xmlValido2 = BuildMinimalCfdi(Uuid2, "EKU9003173C9", "URE180429TM6", "2320.00");
        var xmlSinTimbre = BuildMinimalCfdi(null, "EKU9003173C9", "URE180429TM6", "500.00");
        var xmlRfcCorto = BuildMinimalCfdi("33333333-3333-4333-8333-333333333333", "CORTO", "URE180429TM6", "500.00");

        File.WriteAllText(Path.Combine(_tempDir, "a.xml"), xmlValido1, Encoding.UTF8);
        File.WriteAllText(Path.Combine(_tempDir, "a_duplicado.xml"), xmlValido1, Encoding.UTF8);
        File.WriteAllText(Path.Combine(_tempDir, "b.xml"), xmlValido2, Encoding.UTF8);
        File.WriteAllText(Path.Combine(_tempDir, "sin_tfd.xml"), xmlSinTimbre, Encoding.UTF8);
        File.WriteAllText(Path.Combine(_tempDir, "rfc_invalido.xml"), xmlRfcCorto, Encoding.UTF8);
        File.WriteAllText(Path.Combine(_tempDir, "corrupto.xml"), "<cfdi:Comprobante><roto>", Encoding.UTF8);

        var queried = new ConcurrentBag<string>();
        var client = new StubSatClient((uuid, emisor, receptor, total, _, _) =>
        {
            queried.Add(uuid);
            var efos = uuid == Uuid2 ? "100" : "200";
            var estado = uuid == Uuid2 ? "Cancelado" : "Vigente";
            return Task.FromResult(new EstatusSatResultado(
                Uuid: uuid,
                RfcEmisor: emisor,
                RfcReceptor: receptor,
                Total: total,
                ExpresionImpresa: VerificarEstatusSatUseCase.ConstruirExpresionImpresa(emisor, receptor, total, uuid),
                CodigoEstatus: "S - OK",
                Estado: estado,
                EsCancelable: "No cancelable",
                EstatusCancelacion: null,
                ValidacionEfos: efos,
                InterpretacionEfos: efos == "100" ? "ALERTA EFOS" : "OK",
                EsVigente: estado == "Vigente",
                EsCancelado: estado == "Cancelado",
                ConsultaExitosa: true,
                MensajeError: null,
                FechaConsultaUtc: DateTimeOffset.UtcNow));
        });

        using var coordinator = new SatEstatusCoordinator(new SatConsultaOptions { CacheTtlMinutes = 30, MaxConcurrentRequests = 2 });
        var secOpts = new SatPortSecurityOptions { AllowedDirectories = [_tempDir] };
        var useCase = new VerificarEstatusSatUseCase(
            client,
            coordinator,
            new AllowedDirectoryGuard(secOpts),
            new FileSystemCfdiReader(secOpts),
            new Cfdi40XmlParser());

        var lote1 = await useCase.EjecutarLoteAsync(_tempDir);

        Assert.Equal(6, lote1.TotalComprobantesEvaluados);
        Assert.Equal(2, lote1.TotalConsultasUnicas);
        Assert.Equal(0, lote1.TotalConsultasDesdeCache);
        Assert.Equal(1, lote1.TotalVigentes);
        Assert.Equal(1, lote1.TotalCancelados);
        Assert.Equal(1, lote1.TotalAlertasEfos);
        Assert.Equal(2, lote1.Resultados.Count);
        Assert.Equal(3, lote1.ErroresLectura.Count);
        Assert.Contains(lote1.ErroresLectura, static e => e.CodigoError == "SIN_TIMBRE_FISCAL");
        Assert.Contains(lote1.ErroresLectura, static e => e.CodigoError == "RFC_INVALIDO");
        Assert.Contains(lote1.ErroresLectura, static e => e.CodigoError == "XML_CORRUPTO");
        Assert.Equal(2, queried.Count);

        // Segunda corrida reutiliza caché TTL
        var lote2 = await useCase.EjecutarLoteAsync(_tempDir);
        Assert.Equal(2, lote2.TotalConsultasUnicas);
        Assert.Equal(2, lote2.TotalConsultasDesdeCache);
        Assert.Equal(2, client.CallCount);

        // Prueba sobre archivo .zip individual y bloqueo de Path Traversal / extensión inválida
        var zipPath = Path.Combine(_tempDir, "lote.zip");
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("uno.xml");
            using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
            writer.Write(xmlValido1);
        }

        var loteZip = await useCase.EjecutarLoteAsync(zipPath);
        Assert.Equal(1, loteZip.TotalConsultasUnicas);
        Assert.Equal(1, loteZip.TotalConsultasDesdeCache);

        var txtPath = Path.Combine(_tempDir, "notas.txt");
        File.WriteAllText(txtPath, "texto");
        await Assert.ThrowsAsync<ArgumentException>(() => useCase.EjecutarLoteAsync(txtPath));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => useCase.EjecutarLoteAsync("/etc/passwd"));
    }

    private static void UpdateMax(ref int target, int value)
    {
        int current;
        while (value > (current = Volatile.Read(ref target)))
        {
            if (Interlocked.CompareExchange(ref target, value, current) == current)
            {
                break;
            }
        }
    }

    private static EstatusSatResultado MakeSuccessResult(string uuid, string emisor, string receptor, decimal total) =>
        new(
            Uuid: uuid.ToUpperInvariant(),
            RfcEmisor: emisor.ToUpperInvariant(),
            RfcReceptor: receptor.ToUpperInvariant(),
            Total: total,
            ExpresionImpresa: VerificarEstatusSatUseCase.ConstruirExpresionImpresa(emisor, receptor, total, uuid),
            CodigoEstatus: "S - Comprobante obtenido satisfactoriamente.",
            Estado: "Vigente",
            EsCancelable: "Cancelable sin aceptación",
            EstatusCancelacion: null,
            ValidacionEfos: "200",
            InterpretacionEfos: "RFC no listado",
            EsVigente: true,
            EsCancelado: false,
            ConsultaExitosa: true,
            MensajeError: null,
            FechaConsultaUtc: DateTimeOffset.UtcNow);

    private static string BuildMinimalCfdi(string? uuid, string rfcEmisor, string rfcReceptor, string total)
    {
        var tfd = uuid is null
            ? string.Empty
            : $"""
               <cfdi:Complemento>
                 <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="{uuid}" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
               </cfdi:Complemento>
               """;

        return $"""
            <?xml version="1.0" encoding="utf-8"?>
            <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" Version="4.0" Fecha="2026-11-15T10:00:00" FormaPago="03" MetodoPago="PUE" Moneda="MXN" SubTotal="{total}" Total="{total}" TipoDeComprobante="I" Exportacion="01" LugarExpedicion="64000">
              <cfdi:Emisor Rfc="{rfcEmisor}" Nombre="EMISOR SINTETICO" RegimenFiscal="601"/>
              <cfdi:Receptor Rfc="{rfcReceptor}" Nombre="RECEPTOR SINTETICO" DomicilioFiscalReceptor="64000" RegimenFiscalReceptor="601" UsoCFDI="G03"/>
              {tfd}
            </cfdi:Comprobante>
            """;
    }

    private sealed class StubSatClient(
        Func<string, string, string, decimal, string, CancellationToken, Task<EstatusSatResultado>> handler) : ISatConsultaClient
    {
        private int _callCount;
        public int CallCount => Volatile.Read(ref _callCount);

        public Task<EstatusSatResultado> ConsultarEstatusAsync(
            string uuid,
            string rfcEmisor,
            string rfcReceptor,
            decimal total,
            string expresionImpresa,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _callCount);
            return handler(uuid, rfcEmisor, rfcReceptor, total, expresionImpresa, cancellationToken);
        }
    }

    private sealed class FakeTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtc;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }
}
