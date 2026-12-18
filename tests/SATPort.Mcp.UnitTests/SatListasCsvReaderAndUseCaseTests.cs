using System.Text;
using SATPort.Mcp.Application.Parsers;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Infrastructure.FileSystem;
using SATPort.Mcp.Infrastructure.Security;

namespace SATPort.Mcp.UnitTests;

public sealed class SatListasCsvReaderAndUseCaseTests : IDisposable
{
    private readonly string _tempDir;

    public SatListasCsvReaderAndUseCaseTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"satport-listas-{Guid.NewGuid():N}");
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
    public void LeerArt69B_Utf8BomPreambuloYComillasRfc4180_ParseaTodosLosCampos()
    {
        var csvPath = Path.Combine(_tempDir, "Listado_Completo_69-B.csv");
        var csvContent = """
            "Listado Completo de Contribuyentes (Artículo 69-B del CFF)"
            "Fecha de actualización: 2026-12-01"
            No.,RFC,Nombre del Contribuyente,Situación del contribuyente,Número y fecha de oficio global de presunción,Publicación página SAT presuntos,Publicación DOF presuntos,Número y fecha de oficio global de desvirtuados,Número y fecha de oficio global de definitivos,Publicación página SAT definitivos,Publicación DOF definitivos,Número y fecha de oficio global de sentencia favorable
            1,AAA010101AAA,"CONSTRUCTORA ""EJEMPLO"", S.A. DE C.V.",Definitivo,500-05-2025-001,2025-01-10,2025-01-20,,500-05-2025-099,2025-06-01,2025-06-15,
            2,EKU9003173C9,"PROVEEDORA, SERVICIOS
            INTEGRALES S.C.",Presunto,500-05-2026-010,2026-03-01,2026-03-15,,,,,
            3,URE180429TM6,COMERCIALIZADORA DESVIRTUADA,Desvirtuado,500-05-2025-020,2025-02-01,2025-02-10,500-05-2025-088,,,,
            """;

        var bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        File.WriteAllText(csvPath, csvContent, bom);

        var reader = new SatListasCsvReader(new SatPortSecurityOptions());
        var dict = reader.LeerArt69B(csvPath);

        Assert.Equal(3, dict.Count);
        var def = Assert.Single(dict["AAA010101AAA"]);
        Assert.Equal("CONSTRUCTORA \"EJEMPLO\", S.A. DE C.V.", def.NombreContribuyente);
        Assert.Equal("Definitivo", def.Situacion);
        Assert.Equal("500-05-2025-099", def.OficioDefinitivos);

        var pres = Assert.Single(dict["EKU9003173C9"]);
        Assert.Contains("INTEGRALES S.C.", pres.NombreContribuyente, StringComparison.Ordinal);
        Assert.Equal("Presunto", pres.Situacion);
    }

    [Fact]
    public void LeerArt69_FallbackLatin1TardioDespuesDe32Kb_RebobinaYPreservaAcentosYEne()
    {
        var csvPath = Path.Combine(_tempDir, "Cancelados_Art69.csv");
        var sb = new StringBuilder();
        sb.AppendLine("Listado SAT Datos Abiertos Art. 69");
        sb.AppendLine("RFC,RAZON SOCIAL,TIPO PERSONA,SUPUESTO,FECHA DE PUBLICACION,ENTIDAD FEDERATIVA");

        // > 45 KB de filas ASCII válidas en UTF-8 para cruzar el buffer de 32 KB antes de llegar a bytes Latin-1
        for (var i = 0; i < 850; i++)
        {
            sb.AppendLine($"ZZZ{i:D6}AAA,EMPRESA SINTETICA {i:D4} SA DE CV,Moral,Exigibles,2026-01-15,NUEVO LEON");
        }

        sb.AppendLine("GODE561231GR8,PEÑA Y ÁLVAREZ CONSULTORÍA MÉDICA,Física,No localizado,2026-10-01,CIUDAD DE MÉXICO");
        File.WriteAllText(csvPath, sb.ToString(), Encoding.Latin1);

        var reader = new SatListasCsvReader(new SatPortSecurityOptions());
        var dict = reader.LeerArt69(csvPath);

        Assert.Equal(851, dict.Count);
        var target = Assert.Single(dict["GODE561231GR8"]);
        Assert.Equal("PEÑA Y ÁLVAREZ CONSULTORÍA MÉDICA", target.RazonSocial);
        Assert.Equal("Física", target.TipoPersona);
        Assert.Equal("No localizado", target.Supuesto);
        Assert.Equal("CIUDAD DE MÉXICO", target.EntidadFederativa);
    }

    [Fact]
    public void LeerArt69_ComillasSinCerrarYSinEncabezadoYMaxCsvBytes_LanzanInvalidDataException()
    {
        var unclosedPath = Path.Combine(_tempDir, "unclosed.csv");
        File.WriteAllText(unclosedPath, "RFC,RAZON SOCIAL,SUPUESTO\nAAA010101AAA,\"SIN CIERRE,Firmes", Encoding.UTF8);

        var noHeaderPath = Path.Combine(_tempDir, "sin_header.csv");
        File.WriteAllText(noHeaderPath, "COL1,COL2\n1,2\n", Encoding.UTF8);

        var reader = new SatListasCsvReader(new SatPortSecurityOptions());
        Assert.Throws<InvalidDataException>(() => reader.LeerArt69(unclosedPath));
        Assert.Throws<InvalidDataException>(() => reader.LeerArt69B(noHeaderPath));

        var smallLimitReader = new SatListasCsvReader(new SatPortSecurityOptions { MaxCsvBytes = 20 });
        Assert.Throws<InvalidDataException>(() => smallLimitReader.LeerArt69(unclosedPath));
    }

    [Theory]
    [InlineData("No_localizados_2026.csv", "No localizado")]
    [InlineData("Firmes_sat.csv", "Firmes")]
    [InlineData("Exigibles.csv", "Exigibles")]
    [InlineData("Condonados.csv", "Condonados")]
    [InlineData("Cancelados.csv", "Cancelados")]
    [InlineData("Sentencias.csv", "Sentencias")]
    [InlineData("otros_art69.csv", "Incumplido Art. 69")]
    public void LeerArt69_SinColumnaSupuesto_InfiereSupuestoDesdeNombreArchivo(string fileName, string expectedSupuesto)
    {
        var csvPath = Path.Combine(_tempDir, fileName);
        File.WriteAllText(csvPath, "RFC,RAZON SOCIAL\nEKU9003173C9,EMPRESA PRUEBA\n", Encoding.UTF8);

        var reader = new SatListasCsvReader(new SatPortSecurityOptions());
        var dict = reader.LeerArt69(csvPath);

        var reg = Assert.Single(dict["EKU9003173C9"]);
        Assert.Equal(expectedSupuesto, reg.Supuesto);
    }

    [Fact]
    public void CruzarListasSat_MultiSupuestoDesconocidoMediaRfcGenericoYExposicion_OperaCorrectamente()
    {
        var csv69B = Path.Combine(_tempDir, "art69b.csv");
        File.WriteAllText(csv69B, """
            RFC,Nombre del Contribuyente,Situación del contribuyente,Oficio Definitivos
            AAA010101AAA,PROVEEDOR DEF SA,Definitivo,OF-999
            BBB020202BBB,PROVEEDOR NUEVO ESTATUS,Estatus Nuevo 2027,
            XAXX010101000,PUBLICO EN GENERAL TEST,Definitivo,OF-000
            """, Encoding.UTF8);

        var csv69 = Path.Combine(_tempDir, "art69.csv");
        File.WriteAllText(csv69, """
            RFC,RAZON SOCIAL,SUPUESTO,FECHA PUBLICACION
            EKU9003173C9,EMISOR MULTI SUPUESTO,No localizado,2026-05-01
            EKU9003173C9,EMISOR MULTI SUPUESTO,Firmes,2026-06-01
            CCC030303CCC,CONTRIBUYENTE RARO,Supuesto Futuro Desconocido,2026-07-01
            """, Encoding.UTF8);

        // CFDIs sintéticos:
        // 1) Emisor EKU9003173C9 -> Receptor XAXX010101000 (genérico debe excluirse del escaneo CFDI)
        // 2) Emisor AAA010101AAA -> Receptor EKU9003173C9
        var cfdiDir = Path.Combine(_tempDir, "cfdis");
        Directory.CreateDirectory(cfdiDir);
        File.WriteAllText(Path.Combine(cfdiDir, "f1.xml"), BuildCfdi("11111111-1111-4111-8111-111111111111", "EKU9003173C9", "XAXX010101000", "1000.00"), Encoding.UTF8);
        File.WriteAllText(Path.Combine(cfdiDir, "f2.xml"), BuildCfdi("22222222-2222-4222-8222-222222222222", "AAA010101AAA", "EKU9003173C9", "2500.00"), Encoding.UTF8);

        var secOpts = new SatPortSecurityOptions { AllowedDirectories = [_tempDir] };
        var useCase = new CruzarListasSatUseCase(
            new AllowedDirectoryGuard(secOpts),
            new FileSystemCfdiReader(secOpts),
            new Cfdi40XmlParser(),
            new SatListasCsvReader(secOpts));

        // 1) Sin consultar XAXX010101000 explícitamente: debe quedar excluido
        var resSinGenerico = useCase.Ejecutar(
            rutaOrigenCfdi: cfdiDir,
            rutaCsvArt69B: csv69B,
            rutaCsvArt69: csv69,
            rfcsAConsultar: ["BBB020202BBB", "CCC030303CCC"]);

        Assert.Equal(3, resSinGenerico.TotalRegistrosArt69BCargados);
        Assert.Equal(3, resSinGenerico.TotalRegistrosArt69Cargados);
        // RFCs evaluados: EKU9003173C9, AAA010101AAA, BBB020202BBB, CCC030303CCC (XAXX010101000 excluido)
        Assert.Equal(4, resSinGenerico.TotalRfcsEvaluados);
        Assert.Equal(5, resSinGenerico.TotalCoincidencias); // AAA(1) + EKU(2 multi-supuesto) + BBB(1) + CCC(1)
        Assert.Equal(1, resSinGenerico.TotalAlertasCriticas); // AAA Definitivo
        Assert.Equal(1, resSinGenerico.TotalAlertasAltas);    // EKU No localizado
        Assert.Equal(3, resSinGenerico.TotalAlertasMedias);   // EKU Firmes + BBB desconocido + CCC desconocido
        Assert.DoesNotContain(resSinGenerico.Coincidencias, static c => c.Rfc == "XAXX010101000");

        var ekuMatches = resSinGenerico.Coincidencias.Where(static c => c.Rfc == "EKU9003173C9").ToArray();
        Assert.Equal(2, ekuMatches.Length);
        Assert.All(ekuMatches, static c =>
        {
            Assert.Equal(2, c.CantidadCfdisAsociados);
            Assert.Equal(3500.00m, c.MontoTotalExpuesto);
            Assert.Equal(["Emisor", "Receptor"], c.RolesEnCfdis);
        });

        var bbb = Assert.Single(resSinGenerico.Coincidencias, static c => c.Rfc == "BBB020202BBB");
        Assert.Equal("MEDIA", bbb.Severidad);
        Assert.Contains("verificación manual", bbb.DetalleFiscal, StringComparison.OrdinalIgnoreCase);

        // 2) Si XAXX010101000 se consulta explícitamente en rfcsAConsultar, sí debe evaluarse
        var resConGenerico = useCase.Ejecutar(
            rutaCsvArt69B: csv69B,
            rfcsAConsultar: ["XAXX010101000"]);
        Assert.Equal(1, resConGenerico.TotalCoincidencias);
        Assert.Equal("XAXX010101000", resConGenerico.Coincidencias[0].Rfc);
    }

    [Fact]
    public void CruzarListasSat_PathTraversalYParametrosFaltantes_RechazaConExcepcion()
    {
        var csv69B = Path.Combine(_tempDir, "art69b.csv");
        File.WriteAllText(csv69B, "RFC,Nombre\nAAA010101AAA,TEST\n", Encoding.UTF8);

        var secOpts = new SatPortSecurityOptions { AllowedDirectories = [_tempDir] };
        var useCase = new CruzarListasSatUseCase(
            new AllowedDirectoryGuard(secOpts),
            new FileSystemCfdiReader(secOpts),
            new Cfdi40XmlParser(),
            new SatListasCsvReader(secOpts));

        Assert.Throws<ArgumentException>(() => useCase.Ejecutar(rutaOrigenCfdi: _tempDir));
        Assert.Throws<ArgumentException>(() => useCase.Ejecutar(rutaCsvArt69B: csv69B));
        Assert.Throws<UnauthorizedAccessException>(() => useCase.Ejecutar(rutaCsvArt69B: "/etc/passwd", rfcsAConsultar: ["AAA010101AAA"]));
        Assert.Throws<UnauthorizedAccessException>(() => useCase.Ejecutar(rutaOrigenCfdi: "/etc", rutaCsvArt69B: csv69B));
    }

    [Fact]
    public void CruzarListasSat_MultiplesCsvArt69_DeduplicaRutasYCombinaSupuestosEnUnaPasada()
    {
        var csvFirmes = Path.Combine(_tempDir, "Firmes.csv");
        var csvNoLoc = Path.Combine(_tempDir, "No_localizados.csv");
        var csvExig = Path.Combine(_tempDir, "Exigibles.csv");
        File.WriteAllText(csvFirmes, "RFC,RAZON SOCIAL,SUPUESTO\nEKU9003173C9,EMPRESA UNO,FIRMES\n", Encoding.UTF8);
        File.WriteAllText(csvNoLoc, "RFC,RAZON SOCIAL,SUPUESTO\nEKU9003173C9,EMPRESA UNO,NO LOCALIZADOS\nAAA010101AAA,EMPRESA DOS,NO LOCALIZADOS\n", Encoding.UTF8);
        File.WriteAllText(csvExig, "RFC,RAZON SOCIAL,SUPUESTO\nURE180429TM6,EMPRESA TRES,EXIGIBLES\n", Encoding.UTF8);

        var secOpts = new SatPortSecurityOptions { AllowedDirectories = [_tempDir] };
        var useCase = new CruzarListasSatUseCase(
            new AllowedDirectoryGuard(secOpts),
            new FileSystemCfdiReader(secOpts),
            new Cfdi40XmlParser(),
            new SatListasCsvReader(secOpts));

        // Combina rutaCsvArt69 + rutasCsvArt69 (con duplicado intencional de Firmes.csv)
        var res = useCase.Ejecutar(
            rutaCsvArt69: csvFirmes,
            rutasCsvArt69: [csvFirmes, csvNoLoc, csvExig],
            rfcsAConsultar: ["EKU9003173C9", "AAA010101AAA", "URE180429TM6"]);

        Assert.NotNull(res.RutasCsvArt69);
        Assert.Equal(3, res.RutasCsvArt69!.Count);
        Assert.Equal(4, res.TotalRegistrosArt69Cargados);
        Assert.Equal(4, res.TotalCoincidencias);
        Assert.Equal(2, res.TotalAlertasAltas);   // 2 No localizados
        Assert.Equal(2, res.TotalAlertasMedias);  // Firmes + Exigibles
    }

    private static string BuildCfdi(string uuid, string rfcEmisor, string rfcReceptor, string total) =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" Version="4.0" Fecha="2026-11-15T10:00:00" FormaPago="03" MetodoPago="PUE" Moneda="MXN" SubTotal="{total}" Total="{total}" TipoDeComprobante="I" Exportacion="01" LugarExpedicion="64000">
          <cfdi:Emisor Rfc="{rfcEmisor}" Nombre="EMISOR SINTETICO" RegimenFiscal="601"/>
          <cfdi:Receptor Rfc="{rfcReceptor}" Nombre="RECEPTOR SINTETICO" DomicilioFiscalReceptor="64000" RegimenFiscalReceptor="601" UsoCFDI="G03"/>
          <cfdi:Complemento>
            <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="{uuid}" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
          </cfdi:Complemento>
        </cfdi:Comprobante>
        """;
}
