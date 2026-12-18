using System.Text;
using SATPort.Mcp.Application.Parsers;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Domain.Models;
using SATPort.Mcp.Infrastructure.FileSystem;
using SATPort.Mcp.Infrastructure.Security;

namespace SATPort.Mcp.UnitTests;

public sealed class ImpuestosLocalesTests : IDisposable
{
    private readonly string _tempDir;
    private readonly Cfdi40XmlParser _parser = new();

    public ImpuestosLocalesTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"satport-implocal-{Guid.NewGuid():N}");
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
    public void ParseYValidar_HospedajeIsh3PorCiento_ExtraeYCuadraSinFalsoPositivo()
    {
        var xml = BuildCfdiConImpuestosLocales(
            uuid: "AAAAAAAA-1111-4111-8111-111111111111",
            subTotal: "1000.00",
            ivaTrasladado: "160.00",
            total: "1190.00",
            complementosXml: """
                <cfdi:Complemento>
                  <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="AAAAAAAA-1111-4111-8111-111111111111" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
                  <implocal:ImpuestosLocales xmlns:implocal="http://www.sat.gob.mx/implocal" version="1.0" TotaldeRetenciones="0.00" TotaldeTraslados="30.00">
                    <implocal:TrasladosLocales ImpLocTrasladado="ISH" TasadeTraslado="3.00" Importe="30.00"/>
                  </implocal:ImpuestosLocales>
                </cfdi:Complemento>
                """);

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var parseResult = _parser.Parse(ms, "hospedaje_ish.xml");

        Assert.True(parseResult.EsExitoso);
        var cfdi = parseResult.Comprobante!;
        Assert.Equal(160.00m, cfdi.Impuestos.TotalImpuestosTrasladados);
        Assert.Equal(0m, cfdi.Impuestos.TotalImpuestosRetenidos);
        Assert.Equal(30.00m, cfdi.Impuestos.ImpuestosLocalesTrasladados);
        Assert.Equal(0m, cfdi.Impuestos.ImpuestosLocalesRetenidos);

        var validar = CreateValidarUseCase();
        var coh = validar.EvaluarComprobante(cfdi);

        Assert.True(coh.EsCoherente);
        Assert.Equal(1190.00m, coh.TotalCalculado);
        Assert.Equal(0m, coh.DiferenciaAritmetica);
        Assert.Equal(30.00m, coh.ImpuestosLocalesTrasladados);
        Assert.Equal(0m, coh.ImpuestosLocalesRetenidos);
    }

    [Fact]
    public void ParseYValidar_Construccion5AlMillar_ExtraeRetencionLocalYCuadra()
    {
        var xml = BuildCfdiConImpuestosLocales(
            uuid: "BBBBBBBB-2222-4222-8222-222222222222",
            subTotal: "10000.00",
            ivaTrasladado: "1600.00",
            total: "11550.00",
            complementosXml: """
                <cfdi:Complemento>
                  <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="BBBBBBBB-2222-4222-8222-222222222222" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
                  <implocal:ImpuestosLocales xmlns:implocal="http://www.sat.gob.mx/implocal" version="1.0" TotaldeRetenciones="50.00" TotaldeTraslados="0.00">
                    <implocal:RetencionesLocales ImpLocRetenido="5 AL MILLAR OBRA" TasadeRetencion="0.50" Importe="50.00"/>
                  </implocal:ImpuestosLocales>
                </cfdi:Complemento>
                """);

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var parseResult = _parser.Parse(ms, "construccion_5_millar.xml");

        Assert.True(parseResult.EsExitoso);
        var cfdi = parseResult.Comprobante!;
        Assert.Equal(1600.00m, cfdi.Impuestos.TotalImpuestosTrasladados);
        Assert.Equal(0m, cfdi.Impuestos.TotalImpuestosRetenidos);
        Assert.Equal(0m, cfdi.Impuestos.ImpuestosLocalesTrasladados);
        Assert.Equal(50.00m, cfdi.Impuestos.ImpuestosLocalesRetenidos);

        var coh = CreateValidarUseCase().EvaluarComprobante(cfdi);

        Assert.True(coh.EsCoherente);
        Assert.Equal(11550.00m, coh.TotalCalculado);
        Assert.Equal(0m, coh.DiferenciaAritmetica);
        Assert.Equal(0m, coh.ImpuestosLocalesTrasladados);
        Assert.Equal(50.00m, coh.ImpuestosLocalesRetenidos);
    }

    [Fact]
    public void Parse_AtributosTotaldeOmitidos_SumaImportesDeHijosLocales()
    {
        var xml = BuildCfdiConImpuestosLocales(
            uuid: "CCCCCCCC-3333-4333-8333-333333333333",
            subTotal: "1000.00",
            ivaTrasladado: "160.00",
            total: "1165.00",
            complementosXml: """
                <cfdi:Complemento>
                  <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="CCCCCCCC-3333-4333-8333-333333333333" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
                  <implocal:ImpuestosLocales xmlns:implocal="http://www.sat.gob.mx/implocal" version="1.0">
                    <implocal:TrasladosLocales ImpLocTrasladado="ISH" TasadeTraslado="2.00" Importe="20.00"/>
                    <implocal:TrasladosLocales ImpLocTrasladado="FOMENTO" TasadeTraslado="1.00" Importe="10.00"/>
                    <implocal:RetencionesLocales ImpLocRetenido="RET LOCAL" TasadeRetencion="2.50" Importe="25.00"/>
                  </implocal:ImpuestosLocales>
                </cfdi:Complemento>
                """);

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var parseResult = _parser.Parse(ms, "sin_atributos_totales.xml");

        Assert.True(parseResult.EsExitoso);
        var cfdi = parseResult.Comprobante!;
        Assert.Equal(30.00m, cfdi.Impuestos.ImpuestosLocalesTrasladados);
        Assert.Equal(25.00m, cfdi.Impuestos.ImpuestosLocalesRetenidos);

        var coh = CreateValidarUseCase().EvaluarComprobante(cfdi);
        Assert.True(coh.EsCoherente);
        Assert.Equal(1165.00m, coh.TotalCalculado);
    }

    [Fact]
    public void Parse_ImplocalEnSegundoComplementoSeparadoDeTfd_ExtraeAmbosCorrectamente()
    {
        var xml = BuildCfdiConImpuestosLocales(
            uuid: "DDDDDDDD-4444-4444-8444-444444444444",
            subTotal: "2000.00",
            ivaTrasladado: "320.00",
            total: "2380.00",
            complementosXml: """
                <cfdi:Complemento>
                  <implocal:ImpuestosLocales xmlns:implocal="http://www.sat.gob.mx/implocal" version="1.0" TotaldeRetenciones="0.00" TotaldeTraslados="60.00">
                    <implocal:TrasladosLocales ImpLocTrasladado="ISH" TasadeTraslado="3.00" Importe="60.00"/>
                  </implocal:ImpuestosLocales>
                </cfdi:Complemento>
                <cfdi:Complemento>
                  <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="DDDDDDDD-4444-4444-8444-444444444444" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
                </cfdi:Complemento>
                """);

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var parseResult = _parser.Parse(ms, "dos_complementos.xml");

        Assert.True(parseResult.EsExitoso);
        var cfdi = parseResult.Comprobante!;
        Assert.Equal("DDDDDDDD-4444-4444-8444-444444444444", cfdi.Uuid);
        Assert.Equal(60.00m, cfdi.Impuestos.ImpuestosLocalesTrasladados);

        var coh = CreateValidarUseCase().EvaluarComprobante(cfdi);
        Assert.True(coh.EsCoherente);
        Assert.Equal(2380.00m, coh.TotalCalculado);
    }

    [Theory]
    [InlineData(-10.00, 0.00)]
    [InlineData(0.00, -5.00)]
    public void Validar_ImpuestoLocalNegativo_RechazaConMontoNegativo(decimal localTrasladado, decimal localRetenido)
    {
        var xml = BuildCfdiConImpuestosLocales(
            uuid: "EEEEEEEE-5555-4555-8555-555555555555",
            subTotal: "1000.00",
            ivaTrasladado: "160.00",
            total: (1160.00m + localTrasladado - localRetenido).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
            complementosXml: $"""
                <cfdi:Complemento>
                  <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="EEEEEEEE-5555-4555-8555-555555555555" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
                  <implocal:ImpuestosLocales xmlns:implocal="http://www.sat.gob.mx/implocal" version="1.0" TotaldeTraslados="{localTrasladado:0.00}" TotaldeRetenciones="{localRetenido:0.00}"/>
                </cfdi:Complemento>
                """);

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var cfdi = _parser.Parse(ms, "local_negativo.xml").Comprobante!;
        var coh = CreateValidarUseCase().EvaluarComprobante(cfdi);

        Assert.False(coh.EsCoherente);
        Assert.Contains(coh.Hallazgos, static h => h.Codigo == "MONTO_NEGATIVO");
    }

    [Fact]
    public void Validar_DescuadreAritmeticoConImpuestosLocales_IncluyeTerminosLocalesEnMensaje()
    {
        var xml = BuildCfdiConImpuestosLocales(
            uuid: "FFFFFFFF-6666-4666-8666-666666666666",
            subTotal: "1000.00",
            ivaTrasladado: "160.00",
            total: "1200.00", // Esperado: 1000 + 160 + 30 - 5 = 1185.00
            complementosXml: """
                <cfdi:Complemento>
                  <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="FFFFFFFF-6666-4666-8666-666666666666" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
                  <implocal:ImpuestosLocales xmlns:implocal="http://www.sat.gob.mx/implocal" version="1.0" TotaldeTraslados="30.00" TotaldeRetenciones="5.00"/>
                </cfdi:Complemento>
                """);

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var cfdi = _parser.Parse(ms, "descuadre_local.xml").Comprobante!;
        var coh = CreateValidarUseCase().EvaluarComprobante(cfdi);

        Assert.False(coh.EsCoherente);
        Assert.Equal(1185.00m, coh.TotalCalculado);
        Assert.Equal(15.00m, coh.DiferenciaAritmetica);

        var hallazgo = Assert.Single(coh.Hallazgos, static h => h.Codigo == "DESCUADRE_ARITMETICO_TOTAL");
        Assert.Contains("ImpuestosLocalesTrasladados", hallazgo.Regla, StringComparison.Ordinal);
        Assert.Contains("ImpuestosLocalesRetenidos", hallazgo.Regla, StringComparison.Ordinal);
    }

    [Fact]
    public void AuditarCarpeta_AcumulaTotalesImpuestosLocalesEnResumenGlobalYPorTipo()
    {
        var xmlIsh = BuildCfdiConImpuestosLocales(
            uuid: "11111111-AAAA-4AAA-8AAA-111111111111",
            subTotal: "1000.00",
            ivaTrasladado: "160.00",
            total: "1190.00",
            complementosXml: """
                <cfdi:Complemento>
                  <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="11111111-AAAA-4AAA-8AAA-111111111111" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
                  <implocal:ImpuestosLocales xmlns:implocal="http://www.sat.gob.mx/implocal" version="1.0" TotaldeTraslados="30.00" TotaldeRetenciones="0.00"/>
                </cfdi:Complemento>
                """);

        var xmlObra = BuildCfdiConImpuestosLocales(
            uuid: "22222222-BBBB-4BBB-8BBB-222222222222",
            subTotal: "10000.00",
            ivaTrasladado: "1600.00",
            total: "11550.00",
            complementosXml: """
                <cfdi:Complemento>
                  <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="22222222-BBBB-4BBB-8BBB-222222222222" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
                </cfdi:Complemento>
                <cfdi:Complemento>
                  <implocal:ImpuestosLocales xmlns:implocal="http://www.sat.gob.mx/implocal" version="1.0" TotaldeTraslados="0.00" TotaldeRetenciones="50.00"/>
                </cfdi:Complemento>
                """);

        File.WriteAllText(Path.Combine(_tempDir, "ish.xml"), xmlIsh, Encoding.UTF8);
        File.WriteAllText(Path.Combine(_tempDir, "obra.xml"), xmlObra, Encoding.UTF8);

        var opts = new SatPortSecurityOptions { AllowedDirectories = [_tempDir] };
        var auditar = new AuditarCarpetaCfdiUseCase(
            new AllowedDirectoryGuard(opts),
            new FileSystemCfdiReader(opts),
            _parser);

        var resumen = auditar.Ejecutar(_tempDir);

        Assert.Equal(2, resumen.TotalValidosCfdi40);
        Assert.Equal(30.00m, resumen.SumaImpuestosLocalesTrasladados);
        Assert.Equal(50.00m, resumen.SumaImpuestosLocalesRetenidos);

        var tipoI = Assert.Single(resumen.ResumenPorTipo, static r => r.TipoCodigo == "I");
        Assert.Equal(30.00m, tipoI.ImpuestosLocalesTrasladados);
        Assert.Equal(50.00m, tipoI.ImpuestosLocalesRetenidos);

        Assert.Contains(resumen.Comprobantes, static c => c.ImpuestosLocalesTrasladados == 30.00m && c.ImpuestosLocalesRetenidos == 0m);
        Assert.Contains(resumen.Comprobantes, static c => c.ImpuestosLocalesTrasladados == 0m && c.ImpuestosLocalesRetenidos == 50.00m);
    }

    private ValidarCoherenciaFiscalUseCase CreateValidarUseCase()
    {
        var opts = new SatPortSecurityOptions { AllowedDirectories = [_tempDir] };
        return new ValidarCoherenciaFiscalUseCase(new AllowedDirectoryGuard(opts), _parser);
    }

    private static string BuildCfdiConImpuestosLocales(
        string uuid,
        string subTotal,
        string ivaTrasladado,
        string total,
        string complementosXml) =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4"
                          Version="4.0" Serie="H" Folio="10" Fecha="2026-11-15T10:00:00"
                          FormaPago="03" MetodoPago="PUE" Moneda="MXN"
                          SubTotal="{subTotal}" Total="{total}" TipoDeComprobante="I"
                          Exportacion="01" LugarExpedicion="64000">
          <cfdi:Emisor Rfc="EKU9003173C9" Nombre="HOTEL SINTETICO SA DE CV" RegimenFiscal="601"/>
          <cfdi:Receptor Rfc="URE180429TM6" Nombre="RECEPTOR SINTETICO SA DE CV" DomicilioFiscalReceptor="64000" RegimenFiscalReceptor="601" UsoCFDI="G03"/>
          <cfdi:Conceptos>
            <cfdi:Concepto ClaveProdServ="90111500" Cantidad="1" ClaveUnidad="E48" Descripcion="Servicio" ValorUnitario="{subTotal}" Importe="{subTotal}" ObjetoImp="02">
              <cfdi:Impuestos>
                <cfdi:Traslados>
                  <cfdi:Traslado Base="{subTotal}" Impuesto="002" TipoFactor="Tasa" TasaOCuota="0.160000" Importe="{ivaTrasladado}"/>
                </cfdi:Traslados>
              </cfdi:Impuestos>
            </cfdi:Concepto>
          </cfdi:Conceptos>
          <cfdi:Impuestos TotalImpuestosTrasladados="{ivaTrasladado}">
            <cfdi:Traslados>
              <cfdi:Traslado Base="{subTotal}" Impuesto="002" TipoFactor="Tasa" TasaOCuota="0.160000" Importe="{ivaTrasladado}"/>
            </cfdi:Traslados>
          </cfdi:Impuestos>
          {complementosXml}
        </cfdi:Comprobante>
        """;
}
