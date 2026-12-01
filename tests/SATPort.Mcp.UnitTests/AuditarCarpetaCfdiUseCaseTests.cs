using System.IO.Compression;
using System.Text;
using SATPort.Mcp.Application.Parsers;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Infrastructure.FileSystem;
using SATPort.Mcp.Infrastructure.Security;

namespace SATPort.Mcp.UnitTests;

public sealed class AuditarCarpetaCfdiUseCaseTests
{
    private static string GetFixturesDir() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "cfdi-40-fixtures"));

    private static AuditarCarpetaCfdiUseCase CreateUseCase(params string[] allowedDirs)
    {
        var options = new SatPortSecurityOptions
        {
            AllowedDirectories = [.. allowedDirs]
        };
        return new AuditarCarpetaCfdiUseCase(
            new AllowedDirectoryGuard(options),
            new FileSystemCfdiReader(options),
            new Cfdi40XmlParser());
    }

    [Fact]
    public void Ejecutar_SobreFixturesAnonimizados_ClasificaYSumaConExactitudDecimal()
    {
        var fixturesDir = GetFixturesDir();
        var useCase = CreateUseCase(fixturesDir);

        var result = useCase.Ejecutar(fixturesDir, incluirSubcarpetas: true);

        Assert.Equal(5, result.TotalArchivosEscaneados);
        Assert.Equal(5, result.TotalValidosCfdi40);
        Assert.Equal(0, result.TotalErroresEstructurales);
        Assert.Equal(0, result.TotalDuplicadosUuid);

        // SubTotal: 10000 + 25000 + 2000 + 0 + 15000 = 52000.00
        Assert.Equal(52000.00m, result.SumaSubTotal);
        // Descuento: 2150.50 (nómina)
        Assert.Equal(2150.50m, result.SumaDescuento);
        // Total: 11600 + 23833.33 + 2320 + 0 + 12849.50 = 50602.83
        Assert.Equal(50602.83m, result.SumaTotal);
        // IVA Trasladado: 1600 + 4000 + 320 + 1678.32 (REP 2.0) = 7598.32
        Assert.Equal(7598.32m, result.SumaIvaTrasladado);
        // IVA Retenido: 2666.67 + 1118.88 (REP 2.0) = 3785.55
        Assert.Equal(3785.55m, result.SumaIvaRetenido);
        // ISR Retenido: 2500 + 1048.95 (REP 2.0) + 2150.50 (nómina) = 5699.45
        Assert.Equal(5699.45m, result.SumaIsrRetenido);

        Assert.Contains(result.ResumenPorTipo, static r => r.TipoCodigo == "I" && r.Cantidad == 2);
        Assert.Contains(result.ResumenPorTipo, static r => r.TipoCodigo == "E" && r.Cantidad == 1);
        Assert.Contains(result.ResumenPorTipo, static r => r.TipoCodigo == "P" && r.Cantidad == 1);
        Assert.Contains(result.ResumenPorTipo, static r => r.TipoCodigo == "N" && r.Cantidad == 1);
    }

    [Fact]
    public void Ejecutar_ConFiltroRfcContribuyente_IncluyeSoloCoincidentesYAsignaRol()
    {
        var fixturesDir = GetFixturesDir();
        var useCase = CreateUseCase(fixturesDir);

        var result = useCase.Ejecutar(fixturesDir, incluirSubcarpetas: true, rfcContribuyente: "eku9003173c9");

        Assert.Equal("EKU9003173C9", result.RfcContribuyenteFiltrado);
        Assert.Equal(2, result.Comprobantes.Count);
        Assert.All(result.Comprobantes, static c => Assert.Equal("Emisor", c.RolContribuyente));
        Assert.Equal(13920.00m, result.SumaTotal); // 11600 + 2320
    }

    [Fact]
    public void Ejecutar_ConArchivoZipDuplicadosYCorruptos_ReportaIncidenciasSinFallar()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"satport-zip-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var sampleXml = File.ReadAllText(Path.Combine(GetFixturesDir(), "ingreso_pue_01.xml"));
            var zipPath = Path.Combine(tempDir, "lote_sat.zip");
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                WriteZipEntry(zip, "cfdi_ok.xml", sampleXml);
                WriteZipEntry(zip, "cfdi_duplicado.xml", sampleXml);
                WriteZipEntry(zip, "cfdi_roto.xml", "<cfdi:Comprobante>");
            }

            var useCase = CreateUseCase(tempDir, GetFixturesDir());
            var result = useCase.Ejecutar(tempDir, incluirSubcarpetas: false);

            Assert.Equal(3, result.TotalArchivosEscaneados);
            Assert.Single(result.Comprobantes);
            Assert.Equal(1, result.TotalDuplicadosUuid);
            Assert.Contains(result.Errores, static e => e.CodigoError == "UUID_DUPLICADO");
            Assert.Contains(result.Errores, static e => e.CodigoError == "XML_CORRUPTO");
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Ejecutar_Benchmark1000Xmls_CompletaEnMenosDe1500Milisegundos()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"satport-bench-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var template = File.ReadAllText(Path.Combine(GetFixturesDir(), "ingreso_pue_01.xml"));
            for (var i = 0; i < 1000; i++)
            {
                var uniqueUuid = $"11111111-1111-4111-8111-{i:D12}";
                var xml = template.Replace("11111111-1111-4111-8111-111111111111", uniqueUuid, StringComparison.Ordinal);
                File.WriteAllText(Path.Combine(tempDir, $"cfdi_{i:D4}.xml"), xml, Encoding.UTF8);
            }

            var useCase = CreateUseCase(tempDir, GetFixturesDir());

            // Warmup breve para JIT antes de medir el lote de 1,000 XMLs
            _ = useCase.Ejecutar(GetFixturesDir(), incluirSubcarpetas: false);

            var result = useCase.Ejecutar(tempDir, incluirSubcarpetas: false);

            Assert.Equal(1000, result.TotalArchivosEscaneados);
            Assert.Equal(1000, result.TotalValidosCfdi40);
            Assert.Equal(0, result.TotalErroresEstructurales);
            Assert.Equal(11_600_000.00m, result.SumaTotal);
            Assert.Equal(1_600_000.00m, result.SumaIvaTrasladado);
            Assert.True(
                result.TiempoProcesamientoMs < 1500,
                $"Se esperaba < 1500 ms para 1,000 XMLs, pero tardó {result.TiempoProcesamientoMs} ms.");
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private static void WriteZipEntry(ZipArchive zip, string entryName, string content)
    {
        var entry = zip.CreateEntry(entryName);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }
}
