using System.Text;
using SATPort.Mcp.Application.Parsers;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Infrastructure.FileSystem;
using SATPort.Mcp.Infrastructure.Security;

namespace SATPort.Mcp.UnitTests;

public sealed class ConciliarPpdComplementosUseCaseTests
{
    private static string GetBaseFixturesDir() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "cfdi-40-fixtures"));

    private static string GetAuditCasesDir() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "cfdi-40-casos-auditoria"));

    private static ConciliarPpdComplementosUseCase CreateUseCase(params string[] allowedDirs)
    {
        var options = new SatPortSecurityOptions { AllowedDirectories = [.. allowedDirs] };
        return new ConciliarPpdComplementosUseCase(
            new AllowedDirectoryGuard(options),
            new FileSystemCfdiReader(options),
            new Cfdi40XmlParser());
    }

    [Fact]
    public void Ejecutar_SobreFixturesBase_DetectaPagoParcialYSaldoInsolutoExacto()
    {
        var dir = GetBaseFixturesDir();
        var useCase = CreateUseCase(dir);

        var result = useCase.Ejecutar(dir, "ure180429tm6");

        Assert.Equal("URE180429TM6", result.RfcReceptor);
        Assert.Equal(1, result.TotalFacturasPpd);
        Assert.Equal(0, result.TotalSinComplemento);
        Assert.Equal(1, result.TotalPagosParciales);
        Assert.Equal(0, result.TotalLiquidadas);
        Assert.Equal(0, result.TotalConSobrepago);
        Assert.Equal(1, result.TotalComplementosPagoAnalizados);

        Assert.Equal(23833.33m, result.MontoTotalFacturadoPpd);
        Assert.Equal(10000.00m, result.MontoTotalPagado);
        Assert.Equal(13833.33m, result.MontoTotalSaldoInsoluto);

        var parcial = Assert.Single(result.FacturasPagoParcial);
        Assert.Equal("22222222-2222-4222-8222-222222222222", parcial.UuidFactura);
        Assert.Equal("PARCIAL", parcial.Estado);
        Assert.Equal(13833.33m, parcial.SaldoInsolutoCalculado);
        Assert.Equal(13833.33m, parcial.UltimoSaldoInsolutoReportado);
        Assert.Empty(result.Alertas);
    }

    [Fact]
    public void Ejecutar_SobreCasosAuditoria_ClasificaSinRepLiquidadaYRepHuerfano()
    {
        var dir = GetAuditCasesDir();
        var useCase = CreateUseCase(dir);

        var result = useCase.Ejecutar(dir, "URE180429TM6");

        Assert.Equal(2, result.TotalFacturasPpd);
        Assert.Equal(1, result.TotalSinComplemento);
        Assert.Equal(1, result.TotalLiquidadas);
        Assert.Equal(0, result.TotalPagosParciales);
        Assert.Equal(0, result.TotalConSobrepago);
        Assert.Equal(3, result.TotalComplementosPagoAnalizados);

        // Facturado PPD: 11600.00 (sin REP) + 5800.00 (liquidada en 2 parcialidades) = 17400.00
        Assert.Equal(17400.00m, result.MontoTotalFacturadoPpd);
        Assert.Equal(5800.00m, result.MontoTotalPagado);
        Assert.Equal(11600.00m, result.MontoTotalSaldoInsoluto);

        var sinRep = Assert.Single(result.FacturasSinComplemento);
        Assert.Equal("66666666-6666-4666-8666-666666666666", sinRep.UuidFactura);
        Assert.Equal("SIN_REP", sinRep.Estado);

        var liquidada = Assert.Single(result.FacturasLiquidadas);
        Assert.Equal("77777777-7777-4777-8777-777777777777", liquidada.UuidFactura);
        Assert.Equal("LIQUIDADA", liquidada.Estado);
        Assert.Equal(2, liquidada.NumeroComplementos);
        Assert.Equal(0m, liquidada.SaldoInsolutoCalculado);

        Assert.Contains(result.Alertas, static a => a.Codigo == "PPD_SIN_COMPLEMENTO" && a.UuidFactura == "66666666-6666-4666-8666-666666666666");
        Assert.Contains(result.Alertas, static a => a.Codigo == "COMPLEMENTO_HUERFANO" && a.UuidFactura == "BBBBBBBB-BBBB-4BBB-8BBB-BBBBBBBBBBBB");
    }

    [Fact]
    public void Ejecutar_SobrepagoDescuadreYSecuenciaRotaYMultimoneda_EmiteAlertasExactas()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"satport-ppd-edge-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            // Factura PPD USD $1,000.00
            const string facturaUsd = """
                <?xml version="1.0" encoding="utf-8"?>
                <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital"
                  Version="4.0" Fecha="2026-11-01T10:00:00" FormaPago="99" SubTotal="1000.00" Moneda="USD" TipoCambio="20.00" Total="1000.00" TipoDeComprobante="I" MetodoPago="PPD">
                  <cfdi:Emisor Rfc="EKU9003173C9" RegimenFiscal="601" />
                  <cfdi:Receptor Rfc="URE180429TM6" RegimenFiscalReceptor="601" UsoCFDI="G03" />
                  <cfdi:Complemento>
                    <tfd:TimbreFiscalDigital Version="1.1" UUID="CCCCCCCC-CCCC-4CCC-8CCC-CCCCCCCCCCCC" />
                  </cfdi:Complemento>
                </cfdi:Comprobante>
                """;

            // REP parcialidad 1 pagada en MXN con EquivalenciaDR válida, pero ImpSaldoInsoluto descuadrado (1000 - 600 != 350)
            const string rep1 = """
                <?xml version="1.0" encoding="utf-8"?>
                <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" xmlns:pago20="http://www.sat.gob.mx/Pagos20" xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital"
                  Version="4.0" Fecha="2026-11-10T10:00:00" SubTotal="0" Moneda="XXX" Total="0" TipoDeComprobante="P">
                  <cfdi:Emisor Rfc="EKU9003173C9" RegimenFiscal="601" />
                  <cfdi:Receptor Rfc="URE180429TM6" RegimenFiscalReceptor="601" UsoCFDI="CP01" />
                  <cfdi:Complemento>
                    <pago20:Pagos Version="2.0">
                      <pago20:Pago FechaPago="2026-11-10T09:00:00" FormaDePagoP="03" MonedaP="MXN" TipoCambioP="1" Monto="12000.00">
                        <pago20:DoctoRelacionado IdDocumento="CCCCCCCC-CCCC-4CCC-8CCC-CCCCCCCCCCCC" MonedaDR="USD" EquivalenciaDR="0.05" NumParcialidad="1" ImpSaldoAnt="1000.00" ImpPagado="600.00" ImpSaldoInsoluto="350.00" />
                      </pago20:Pago>
                    </pago20:Pagos>
                    <tfd:TimbreFiscalDigital Version="1.1" UUID="DDDDDDDD-1111-4DDD-8DDD-DDDDDDDDDDDD" />
                  </cfdi:Complemento>
                </cfdi:Comprobante>
                """;

            // REP parcialidad 3 (salto de 1->3) que provoca sobrepago (600 + 500 = 1100 > 1000) y sin EquivalenciaDR en multimoneda
            const string rep3 = """
                <?xml version="1.0" encoding="utf-8"?>
                <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" xmlns:pago20="http://www.sat.gob.mx/Pagos20" xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital"
                  Version="4.0" Fecha="2026-11-20T10:00:00" SubTotal="0" Moneda="XXX" Total="0" TipoDeComprobante="P">
                  <cfdi:Emisor Rfc="EKU9003173C9" RegimenFiscal="601" />
                  <cfdi:Receptor Rfc="URE180429TM6" RegimenFiscalReceptor="601" UsoCFDI="CP01" />
                  <cfdi:Complemento>
                    <pago20:Pagos Version="2.0">
                      <pago20:Pago FechaPago="2026-11-20T09:00:00" FormaDePagoP="03" MonedaP="MXN" TipoCambioP="1" Monto="10000.00">
                        <pago20:DoctoRelacionado IdDocumento="CCCCCCCC-CCCC-4CCC-8CCC-CCCCCCCCCCCC" MonedaDR="USD" NumParcialidad="3" ImpSaldoAnt="500.00" ImpPagado="500.00" ImpSaldoInsoluto="0.00" />
                      </pago20:Pago>
                    </pago20:Pagos>
                    <tfd:TimbreFiscalDigital Version="1.1" UUID="DDDDDDDD-3333-4DDD-8DDD-DDDDDDDDDDDD" />
                  </cfdi:Complemento>
                </cfdi:Comprobante>
                """;

            File.WriteAllText(Path.Combine(tempDir, "f.xml"), facturaUsd, Encoding.UTF8);
            File.WriteAllText(Path.Combine(tempDir, "p1.xml"), rep1, Encoding.UTF8);
            File.WriteAllText(Path.Combine(tempDir, "p3.xml"), rep3, Encoding.UTF8);

            var useCase = CreateUseCase(tempDir);
            var result = useCase.Ejecutar(tempDir, "URE180429TM6");

            Assert.Equal(1, result.TotalFacturasPpd);
            Assert.Equal(1, result.TotalConSobrepago);
            Assert.Contains(result.Alertas, static a => a.Codigo == "DESCUADRE_SALDO_INSOLUTO");
            Assert.Contains(result.Alertas, static a => a.Codigo == "SECUENCIA_PARCIALIDAD_INCONSISTENTE");
            Assert.Contains(result.Alertas, static a => a.Codigo == "PAGO_MONEDA_EXTRANJERA");
            Assert.Contains(result.Alertas, static a => a.Codigo == "EQUIVALENCIA_DR_INVALIDA");
            Assert.Contains(result.Alertas, static a => a.Codigo == "SOBREPAGO");
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Ejecutar_DirectorioNoAutorizado_BloqueaPathTraversal()
    {
        var useCase = CreateUseCase(GetAuditCasesDir());
        Assert.Throws<UnauthorizedAccessException>(() => useCase.Ejecutar(GetBaseFixturesDir(), "URE180429TM6"));
        Assert.Throws<ArgumentException>(() => useCase.Ejecutar(GetAuditCasesDir(), "   "));
    }

    [Fact]
    public void Ejecutar_ParcialidadDuplicadaSaldoInicialDistintoMonedaYErroresLectura_ReportaIncidencias()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"satport-ppd-extra-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            const string factura = """
                <?xml version="1.0" encoding="utf-8"?>
                <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital"
                  Version="4.0" Fecha="2026-11-01T10:00:00" FormaPago="99" SubTotal="1000.00" Moneda="MXN" Total="1160.00" TipoDeComprobante="I" MetodoPago="PPD">
                  <cfdi:Emisor Rfc="EKU9003173C9" RegimenFiscal="601" />
                  <cfdi:Receptor Rfc="URE180429TM6" RegimenFiscalReceptor="601" UsoCFDI="G03" />
                  <cfdi:Complemento>
                    <tfd:TimbreFiscalDigital Version="1.1" UUID="EEEEEEEE-EEEE-4EEE-8EEE-EEEEEEEEEEEE" />
                  </cfdi:Complemento>
                </cfdi:Comprobante>
                """;

            const string sinTimbre = """
                <?xml version="1.0" encoding="utf-8"?>
                <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4"
                  Version="4.0" Fecha="2026-11-01T10:00:00" FormaPago="99" SubTotal="100.00" Moneda="MXN" Total="116.00" TipoDeComprobante="I" MetodoPago="PPD">
                  <cfdi:Emisor Rfc="EKU9003173C9" RegimenFiscal="601" />
                  <cfdi:Receptor Rfc="URE180429TM6" RegimenFiscalReceptor="601" UsoCFDI="G03" />
                </cfdi:Comprobante>
                """;

            // Parcialidad 1 con ImpSaldoAnt != 1160, MonedaDR=USD != MXN, EquivalenciaDR != 1 con MonedaP==MonedaDR, e ImpPagado=0
            const string repA = """
                <?xml version="1.0" encoding="utf-8"?>
                <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" xmlns:pago20="http://www.sat.gob.mx/Pagos20" xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital"
                  Version="4.0" Fecha="2026-11-05T10:00:00" SubTotal="0" Moneda="XXX" Total="0" TipoDeComprobante="P">
                  <cfdi:Emisor Rfc="EKU9003173C9" RegimenFiscal="601" />
                  <cfdi:Receptor Rfc="URE180429TM6" RegimenFiscalReceptor="601" UsoCFDI="CP01" />
                  <cfdi:Complemento>
                    <pago20:Pagos Version="2.0">
                      <pago20:Pago FechaPago="2026-11-05T09:00:00" FormaDePagoP="03" MonedaP="USD" TipoCambioP="20" Monto="100.00">
                        <pago20:DoctoRelacionado IdDocumento="EEEEEEEE-EEEE-4EEE-8EEE-EEEEEEEEEEEE" MonedaDR="USD" EquivalenciaDR="2" NumParcialidad="1" ImpSaldoAnt="900.00" ImpPagado="0.00" ImpSaldoInsoluto="900.00" />
                      </pago20:Pago>
                    </pago20:Pagos>
                    <tfd:TimbreFiscalDigital Version="1.1" UUID="FFFFFFFF-1111-4FFF-8FFF-FFFFFFFFFFFF" />
                  </cfdi:Complemento>
                </cfdi:Comprobante>
                """;

            // Parcialidad 1 duplicada
            const string repB = """
                <?xml version="1.0" encoding="utf-8"?>
                <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" xmlns:pago20="http://www.sat.gob.mx/Pagos20" xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital"
                  Version="4.0" Fecha="2026-11-06T10:00:00" SubTotal="0" Moneda="XXX" Total="0" TipoDeComprobante="P">
                  <cfdi:Emisor Rfc="EKU9003173C9" RegimenFiscal="601" />
                  <cfdi:Receptor Rfc="URE180429TM6" RegimenFiscalReceptor="601" UsoCFDI="CP01" />
                  <cfdi:Complemento>
                    <pago20:Pagos Version="2.0">
                      <pago20:Pago FechaPago="2026-11-06T09:00:00" FormaDePagoP="03" MonedaP="MXN" TipoCambioP="1" Monto="500.00">
                        <pago20:DoctoRelacionado IdDocumento="EEEEEEEE-EEEE-4EEE-8EEE-EEEEEEEEEEEE" MonedaDR="MXN" EquivalenciaDR="1" NumParcialidad="1" ImpSaldoAnt="1160.00" ImpPagado="500.00" ImpSaldoInsoluto="660.00" />
                      </pago20:Pago>
                    </pago20:Pagos>
                    <tfd:TimbreFiscalDigital Version="1.1" UUID="FFFFFFFF-2222-4FFF-8FFF-FFFFFFFFFFFF" />
                  </cfdi:Complemento>
                </cfdi:Comprobante>
                """;

            File.WriteAllText(Path.Combine(tempDir, "f1.xml"), factura, Encoding.UTF8);
            File.WriteAllText(Path.Combine(tempDir, "f1_dup.xml"), factura, Encoding.UTF8);
            File.WriteAllText(Path.Combine(tempDir, "sin_timbre.xml"), sinTimbre, Encoding.UTF8);
            File.WriteAllText(Path.Combine(tempDir, "corrupto.xml"), "<roto>", Encoding.UTF8);
            File.WriteAllText(Path.Combine(tempDir, "repA.xml"), repA, Encoding.UTF8);
            File.WriteAllText(Path.Combine(tempDir, "repB.xml"), repB, Encoding.UTF8);

            var useCase = CreateUseCase(tempDir);
            var res = useCase.Ejecutar(tempDir, "URE180429TM6");

            Assert.Contains(res.ErroresLectura, static e => e.CodigoError == "UUID_DUPLICADO");
            Assert.Contains(res.ErroresLectura, static e => e.CodigoError == "SIN_TIMBRE_FISCAL");
            Assert.Contains(res.ErroresLectura, static e => e.CodigoError == "XML_CORRUPTO");
            Assert.Contains(res.Alertas, static a => a.Codigo == "IMPORTE_PAGO_INVALIDO");
            Assert.Contains(res.Alertas, static a => a.Codigo == "MONEDA_DR_INCONSISTENTE");
            Assert.Contains(res.Alertas, static a => a.Codigo == "EQUIVALENCIA_DR_INVALIDA");
            Assert.Contains(res.Alertas, static a => a.Codigo == "SECUENCIA_PARCIALIDAD_INCONSISTENTE");
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Ejecutar_FacturaUsdPagadaEnUsd_EmiteInfoMonedaExtranjeraSinErrorEquivalencia()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"satport-ppd-usd-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            const string facturaUsd = """
                <?xml version="1.0" encoding="utf-8"?>
                <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital"
                  Version="4.0" Fecha="2026-11-01T10:00:00" FormaPago="99" SubTotal="500.00" Moneda="USD" TipoCambio="20.00" Total="500.00" TipoDeComprobante="I" MetodoPago="PPD">
                  <cfdi:Emisor Rfc="EKU9003173C9" RegimenFiscal="601" />
                  <cfdi:Receptor Rfc="URE180429TM6" RegimenFiscalReceptor="601" UsoCFDI="G03" />
                  <cfdi:Complemento>
                    <tfd:TimbreFiscalDigital Version="1.1" UUID="12121212-1212-4121-8121-121212121212" />
                  </cfdi:Complemento>
                </cfdi:Comprobante>
                """;

            const string repUsd = """
                <?xml version="1.0" encoding="utf-8"?>
                <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" xmlns:pago20="http://www.sat.gob.mx/Pagos20" xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital"
                  Version="4.0" Fecha="2026-11-10T10:00:00" SubTotal="0" Moneda="XXX" Total="0" TipoDeComprobante="P">
                  <cfdi:Emisor Rfc="EKU9003173C9" RegimenFiscal="601" />
                  <cfdi:Receptor Rfc="URE180429TM6" RegimenFiscalReceptor="601" UsoCFDI="CP01" />
                  <cfdi:Complemento>
                    <pago20:Pagos Version="2.0">
                      <pago20:Pago FechaPago="2026-11-10T09:00:00" FormaDePagoP="03" MonedaP="USD" TipoCambioP="20.00" Monto="500.00">
                        <pago20:DoctoRelacionado IdDocumento="12121212-1212-4121-8121-121212121212" MonedaDR="USD" EquivalenciaDR="1" NumParcialidad="1" ImpSaldoAnt="500.00" ImpPagado="500.00" ImpSaldoInsoluto="0.00" />
                      </pago20:Pago>
                    </pago20:Pagos>
                    <tfd:TimbreFiscalDigital Version="1.1" UUID="13131313-1313-4131-8131-131313131313" />
                  </cfdi:Complemento>
                </cfdi:Comprobante>
                """;

            File.WriteAllText(Path.Combine(tempDir, "f_usd.xml"), facturaUsd, Encoding.UTF8);
            File.WriteAllText(Path.Combine(tempDir, "p_usd.xml"), repUsd, Encoding.UTF8);

            var useCase = CreateUseCase(tempDir);
            var res = useCase.Ejecutar(tempDir, "URE180429TM6");

            Assert.Equal(1, res.TotalLiquidadas);
            Assert.Contains(res.Alertas, static a => a.Codigo == "PAGO_MONEDA_EXTRANJERA" && a.Severidad == "INFO");
            Assert.DoesNotContain(res.Alertas, static a => a.Codigo == "EQUIVALENCIA_DR_INVALIDA");
            Assert.DoesNotContain(res.Alertas, static a => a.Severidad == "ERROR");
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Ejecutar_SaldoInsolutoNegativoDeUnCentavo_DisparaSobrepago()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"satport-ppd-neg-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            const string factura = """
                <?xml version="1.0" encoding="utf-8"?>
                <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital"
                  Version="4.0" Fecha="2026-11-01T10:00:00" FormaPago="99" SubTotal="100.00" Moneda="MXN" Total="116.00" TipoDeComprobante="I" MetodoPago="PPD">
                  <cfdi:Emisor Rfc="EKU9003173C9" RegimenFiscal="601" />
                  <cfdi:Receptor Rfc="URE180429TM6" RegimenFiscalReceptor="601" UsoCFDI="G03" />
                  <cfdi:Complemento>
                    <tfd:TimbreFiscalDigital Version="1.1" UUID="14141414-1414-4141-8141-141414141414" />
                  </cfdi:Complemento>
                </cfdi:Comprobante>
                """;

            const string repNegativo = """
                <?xml version="1.0" encoding="utf-8"?>
                <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" xmlns:pago20="http://www.sat.gob.mx/Pagos20" xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital"
                  Version="4.0" Fecha="2026-11-10T10:00:00" SubTotal="0" Moneda="XXX" Total="0" TipoDeComprobante="P">
                  <cfdi:Emisor Rfc="EKU9003173C9" RegimenFiscal="601" />
                  <cfdi:Receptor Rfc="URE180429TM6" RegimenFiscalReceptor="601" UsoCFDI="CP01" />
                  <cfdi:Complemento>
                    <pago20:Pagos Version="2.0">
                      <pago20:Pago FechaPago="2026-11-10T09:00:00" FormaDePagoP="03" MonedaP="MXN" TipoCambioP="1" Monto="116.01">
                        <pago20:DoctoRelacionado IdDocumento="14141414-1414-4141-8141-141414141414" MonedaDR="MXN" EquivalenciaDR="1" NumParcialidad="1" ImpSaldoAnt="116.00" ImpPagado="116.01" ImpSaldoInsoluto="-0.01" />
                      </pago20:Pago>
                    </pago20:Pagos>
                    <tfd:TimbreFiscalDigital Version="1.1" UUID="15151515-1515-4151-8151-151515151515" />
                  </cfdi:Complemento>
                </cfdi:Comprobante>
                """;

            File.WriteAllText(Path.Combine(tempDir, "f.xml"), factura, Encoding.UTF8);
            File.WriteAllText(Path.Combine(tempDir, "p_neg.xml"), repNegativo, Encoding.UTF8);

            var useCase = CreateUseCase(tempDir);
            var res = useCase.Ejecutar(tempDir, "URE180429TM6");

            Assert.Equal(1, res.TotalConSobrepago);
            Assert.Equal(0, res.TotalLiquidadas);
            Assert.Contains(res.Alertas, static a => a.Codigo == "SOBREPAGO" && a.Severidad == "ERROR");
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
