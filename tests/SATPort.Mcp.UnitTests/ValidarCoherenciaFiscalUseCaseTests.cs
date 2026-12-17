using SATPort.Mcp.Application.Parsers;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Domain.Models;
using SATPort.Mcp.Infrastructure.Security;

namespace SATPort.Mcp.UnitTests;

public sealed class ValidarCoherenciaFiscalUseCaseTests
{
    private static string GetBaseFixturesDir() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "cfdi-40-fixtures"));

    private static string GetAuditCasesDir() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "cfdi-40-casos-auditoria"));

    private static ValidarCoherenciaFiscalUseCase CreateUseCase(params string[] allowedDirs)
    {
        var options = new SatPortSecurityOptions { AllowedDirectories = [.. allowedDirs] };
        return new ValidarCoherenciaFiscalUseCase(new AllowedDirectoryGuard(options), new Cfdi40XmlParser());
    }

    [Theory]
    [InlineData("ingreso_pue_01.xml")]
    [InlineData("ingreso_ppd_con_retenciones_02.xml")]
    [InlineData("egreso_nota_credito_03.xml")]
    [InlineData("pago_rep20_04.xml")]
    [InlineData("nomina_12_05.xml")]
    public void Ejecutar_SobreTodosLosFixturesBaseValidos_EsCoherenteSinErrores(string fixtureFile)
    {
        var dir = GetBaseFixturesDir();
        var useCase = CreateUseCase(dir);

        var result = useCase.Ejecutar(Path.Combine(dir, fixtureFile));

        Assert.True(result.EsCoherente, $"Hallazgos inesperados en {fixtureFile}: {string.Join("; ", result.Hallazgos.Select(h => $"{h.Codigo}: {h.Detalle}"))}");
        Assert.Equal(0, result.TotalErrores);
    }

    [Fact]
    public void Ejecutar_FacturaPueConFormaPago99YUsoCfdiInvalido_DetectaAmbosErrores()
    {
        var dir = GetAuditCasesDir();
        var useCase = CreateUseCase(dir);

        var result = useCase.Ejecutar(Path.Combine(dir, "incoherente_pue_forma99_usocfdi.xml"));

        Assert.False(result.EsCoherente);
        Assert.Contains(result.Hallazgos, static h => h.Codigo == "PUE_CON_FORMA_PAGO_99" && h.Severidad == "ERROR");
        Assert.Contains(result.Hallazgos, static h => h.Codigo == "USOCFDI_INCOMPATIBLE_REGIMEN" && h.Severidad == "ERROR");
    }

    [Fact]
    public void Ejecutar_FacturaConDescuadreAritmetico_ReportaErrorConDiferenciaExacta()
    {
        var dir = GetAuditCasesDir();
        var useCase = CreateUseCase(dir);

        var result = useCase.Ejecutar(Path.Combine(dir, "incoherente_descuadre_aritmetico.xml"));

        Assert.False(result.EsCoherente);
        Assert.Equal(1160.00m, result.TotalCalculado);
        Assert.Equal(1200.00m, result.TotalDeclarado);
        Assert.Equal(40.00m, result.DiferenciaAritmetica);
        Assert.Contains(result.Hallazgos, static h => h.Codigo == "DESCUADRE_ARITMETICO_TOTAL");
    }

    [Fact]
    public void Ejecutar_RutaFueraDeAllowedDirectories_BloqueaPathTraversal()
    {
        var useCase = CreateUseCase(GetAuditCasesDir());
        var fueraDeAmbito = Path.Combine(GetBaseFixturesDir(), "ingreso_pue_01.xml");

        Assert.Throws<UnauthorizedAccessException>(() => useCase.Ejecutar(fueraDeAmbito));
    }

    [Fact]
    public void EvaluarComprobante_ToleranciaRedondeo001_PasaSinError_Pero002Falla()
    {
        var useCase = CreateUseCase(GetBaseFixturesDir());

        var cfdiCon001 = CreateBaseCfdi(total: 1160.01m);
        var cfdiCon002 = CreateBaseCfdi(total: 1160.02m);

        var resOk = useCase.EvaluarComprobante(cfdiCon001);
        var resFail = useCase.EvaluarComprobante(cfdiCon002);

        Assert.True(resOk.EsCoherente);
        Assert.Equal(0.01m, resOk.DiferenciaAritmetica);

        Assert.False(resFail.EsCoherente);
        Assert.Equal(0.02m, resFail.DiferenciaAritmetica);
        Assert.Contains(resFail.Hallazgos, static h => h.Codigo == "DESCUADRE_ARITMETICO_TOTAL");
    }

    [Fact]
    public void EvaluarComprobante_PpdConFormaPagoDistinta99_YVersion33_YSinUuid_ReportaTodosLosErrores()
    {
        var useCase = CreateUseCase(GetBaseFixturesDir());
        var cfdi = CreateBaseCfdi(
            version: "3.3",
            uuid: null,
            metodoPago: "PPD",
            formaPago: "03",
            regimenReceptor: "999",
            usoCfdi: "P01");

        var res = useCase.EvaluarComprobante(cfdi);

        Assert.False(res.EsCoherente);
        Assert.Contains(res.Hallazgos, static h => h.Codigo == "VERSION_NO_40");
        Assert.Contains(res.Hallazgos, static h => h.Codigo == "SIN_TIMBRE_FISCAL");
        Assert.Contains(res.Hallazgos, static h => h.Codigo == "PPD_CON_FORMA_PAGO_DISTINTA_99");
        Assert.Contains(res.Hallazgos, static h => h.Codigo == "REGIMEN_RECEPTOR_INVALIDO");
        Assert.Contains(res.Hallazgos, static h => h.Codigo == "USOCFDI_INVALIDO");
    }

    [Fact]
    public void EvaluarComprobante_RfcPersonaFisicaConRegimenMoral_EmiteAdvertencia()
    {
        var useCase = CreateUseCase(GetBaseFixturesDir());
        // RFC 13 chars (PF) con régimen 601 (solo PM)
        var cfdi = CreateBaseCfdi(rfcReceptor: "GODE561231GR8", regimenReceptor: "601", usoCfdi: "G03");

        var res = useCase.EvaluarComprobante(cfdi);

        Assert.True(res.EsCoherente); // Es advertencia, no error bloqueante por sí sola
        Assert.Equal(1, res.TotalAdvertencias);
        Assert.Contains(res.Hallazgos, static h => h.Codigo == "RFC_REGIMEN_TIPO_PERSONA_INCOHERENTE" && h.Severidad == "ADVERTENCIA");
    }

    [Fact]
    public void EvaluarComprobante_PagoIncoherenteYNominaYTraslado_DetectaInvariantes()
    {
        var useCase = CreateUseCase(GetBaseFixturesDir());

        var pagoInvalido = CreateBaseCfdi(
            tipo: CfdiTipoComprobante.Pago,
            subTotal: 100m,
            total: 100m,
            moneda: "MXN",
            metodoPago: "PUE",
            formaPago: "03",
            usoCfdi: "G03");

        var resPago = useCase.EvaluarComprobante(pagoInvalido);
        Assert.False(resPago.EsCoherente);
        Assert.Contains(resPago.Hallazgos, static h => h.Codigo == "CFDI_PAGO_INCOHERENTE");

        var nominaInvalida = CreateBaseCfdi(
            tipo: CfdiTipoComprobante.Nomina,
            subTotal: 10000m,
            descuento: 1000m,
            total: 9000m,
            metodoPago: "PPD",
            formaPago: "99",
            regimenReceptor: "612",
            usoCfdi: "G03");

        var resNomina = useCase.EvaluarComprobante(nominaInvalida);
        Assert.False(resNomina.EsCoherente);
        Assert.Contains(resNomina.Hallazgos, static h => h.Codigo == "CFDI_NOMINA_INCOHERENTE");

        var trasladoInvalido = CreateBaseCfdi(
            tipo: CfdiTipoComprobante.Traslado,
            subTotal: 50m,
            total: 50m,
            moneda: "MXN",
            metodoPago: "PUE",
            formaPago: "01",
            usoCfdi: "S01");

        var resTraslado = useCase.EvaluarComprobante(trasladoInvalido);
        Assert.False(resTraslado.EsCoherente);
        Assert.Contains(resTraslado.Hallazgos, static h => h.Codigo == "CFDI_TRASLADO_INCOHERENTE");
    }

    [Fact]
    public void EvaluarComprobante_MontosNegativosDescuentoExcesivoMetodoInvalidoYRepDescuadrado_DetectaTodos()
    {
        var useCase = CreateUseCase(GetBaseFixturesDir());

        var negativo = CreateBaseCfdi(subTotal: -10m, descuento: 50m, total: -60m, metodoPago: "XYZ");
        var resNeg = useCase.EvaluarComprobante(negativo);
        Assert.Contains(resNeg.Hallazgos, static h => h.Codigo == "MONTO_NEGATIVO");
        Assert.Contains(resNeg.Hallazgos, static h => h.Codigo == "DESCUENTO_MAYOR_SUBTOTAL");
        Assert.Contains(resNeg.Hallazgos, static h => h.Codigo == "METODO_PAGO_INVALIDO");

        var pagoConDrRoto = CreateBaseCfdi(
            tipo: CfdiTipoComprobante.Pago,
            subTotal: 0m,
            total: 0m,
            moneda: "XXX",
            metodoPago: null,
            formaPago: null,
            usoCfdi: "CP01") with
        {
            Pagos =
            [
                new CfdiPagoResumen(
                    FechaPago: DateTimeOffset.UtcNow,
                    FormaDePagoP: "03",
                    MonedaP: "MXN",
                    Monto: 0m,
                    TipoCambioP: 1m,
                    DoctosRelacionados:
                    [
                        new CfdiPagoDoctoRelacionado("22222222-2222-4222-8222-222222222222", "A", "1", "MXN", 1, 100m, 0m, -10m, 1m)
                    ])
            ]
        };

        var resPagoRoto = useCase.EvaluarComprobante(pagoConDrRoto);
        Assert.False(resPagoRoto.EsCoherente);
        Assert.Contains(resPagoRoto.Hallazgos, static h => h.Codigo == "DESCUADRE_SALDO_INSOLUTO_REP");
        Assert.Contains(resPagoRoto.Hallazgos, static h => h.Codigo == "CFDI_PAGO_INCOHERENTE");

        var desconocido = CreateBaseCfdi(tipo: CfdiTipoComprobante.Desconocido);
        var resDesc = useCase.EvaluarComprobante(desconocido);
        Assert.Contains(resDesc.Hallazgos, static h => h.Codigo == "TIPO_COMPROBANTE_INVALIDO");
    }

    [Fact]
    public void Ejecutar_ArchivoXmlCorruptoOXxe_RetornaResultadoNoCoherenteConErrorEstructural()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"satport-coh-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var corruptoPath = Path.Combine(tempDir, "corrupto.xml");
            File.WriteAllText(corruptoPath, "<cfdi:Comprobante><roto>");

            var useCase = CreateUseCase(tempDir);
            var res = useCase.Ejecutar(corruptoPath);

            Assert.False(res.EsCoherente);
            Assert.Equal(1, res.TotalErrores);
            Assert.Contains(res.Hallazgos, static h => h.Codigo == "XML_CORRUPTO");
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void EjecutarLote_DirectorioYZip_EvaluaTodosLosXmlYBloqueaRutaNoAutorizada()
    {
        var fixturesDir = GetBaseFixturesDir();
        var tempDir = Path.Combine(Path.GetTempPath(), $"satport_lote_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var zipPath = Path.Combine(tempDir, "lote.zip");
            System.IO.Compression.ZipFile.CreateFromDirectory(fixturesDir, zipPath);
            var txtPath = Path.Combine(tempDir, "notas.txt");
            File.WriteAllText(txtPath, "hola");

            var secOpts = new SatPortSecurityOptions { AllowedDirectories = [tempDir] };
            var useCase = new ValidarCoherenciaFiscalUseCase(
                new AllowedDirectoryGuard(secOpts),
                new Cfdi40XmlParser(),
                new SATPort.Mcp.Infrastructure.FileSystem.FileSystemCfdiReader(secOpts));

            var resZip = useCase.EjecutarLote(zipPath);
            Assert.Equal(5, resZip.TotalArchivosEvaluados);
            Assert.Equal(5, resZip.TotalCoherentes);
            Assert.Equal(0, resZip.TotalIncoherentes);
            Assert.Equal(0, resZip.TotalErrores);

            var resDir = useCase.EjecutarLote(tempDir, incluirSubcarpetas: true);
            Assert.Equal(5, resDir.TotalArchivosEvaluados);
            Assert.Equal(5, resDir.TotalCoherentes);

            Assert.Throws<ArgumentException>(() => useCase.EjecutarLote(txtPath));
            Assert.Throws<UnauthorizedAccessException>(() => useCase.EjecutarLote(fixturesDir));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private static CfdiComprobante CreateBaseCfdi(
        string version = "4.0",
        string? uuid = "11111111-1111-4111-8111-111111111111",
        CfdiTipoComprobante tipo = CfdiTipoComprobante.Ingreso,
        string? metodoPago = "PUE",
        string? formaPago = "03",
        string moneda = "MXN",
        decimal subTotal = 1000.00m,
        decimal descuento = 0m,
        decimal total = 1160.00m,
        string rfcReceptor = "URE180429TM6",
        string? regimenReceptor = "601",
        string? usoCfdi = "G03")
    {
        var impuestos = tipo is CfdiTipoComprobante.Ingreso or CfdiTipoComprobante.Egreso
            ? new CfdiImpuestosResumen(160.00m, 0m, 160.00m, 0m, 0m, 0m)
            : CfdiImpuestosResumen.Empty;

        return new CfdiComprobante(
            ArchivoOrigen: "test.xml",
            Version: version,
            Uuid: uuid,
            TipoDeComprobante: tipo,
            Serie: "A",
            Folio: "1",
            Fecha: new DateTimeOffset(2026, 11, 15, 10, 0, 0, TimeSpan.FromHours(-6)),
            MetodoPago: metodoPago,
            FormaPago: formaPago,
            Moneda: moneda,
            TipoCambio: 1m,
            SubTotal: subTotal,
            Descuento: descuento,
            Total: total,
            LugarExpedicion: "64000",
            Emisor: new CfdiEmisor("EKU9003173C9", "EMISOR PRUEBA", "601"),
            Receptor: new CfdiReceptor(rfcReceptor, "RECEPTOR PRUEBA", "65000", regimenReceptor, usoCfdi),
            Impuestos: impuestos,
            Pagos: []);
    }
}
