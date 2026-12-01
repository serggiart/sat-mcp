using System.Text;
using SATPort.Mcp.Application.Parsers;
using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.UnitTests;

public sealed class Cfdi40XmlParserTests
{
    private readonly Cfdi40XmlParser _parser = new();

    private static string GetFixturePath(string fileName) =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "cfdi-40-fixtures", fileName));

    [Fact]
    public void Parse_IngresoConRetenciones_ExtraeMontosDecimalesExactos()
    {
        using var fs = File.OpenRead(GetFixturePath("ingreso_ppd_con_retenciones_02.xml"));

        var result = _parser.Parse(fs, "ingreso_ppd_con_retenciones_02.xml");

        Assert.True(result.EsExitoso);
        Assert.NotNull(result.Comprobante);
        var c = result.Comprobante!;
        Assert.True(c.EsVersion40);
        Assert.Equal(CfdiTipoComprobante.Ingreso, c.TipoDeComprobante);
        Assert.Equal("22222222-2222-4222-8222-222222222222", c.Uuid);
        Assert.Equal("PPD", c.MetodoPago);
        Assert.Equal("99", c.FormaPago);
        Assert.Equal(25000.00m, c.SubTotal);
        Assert.Equal(23833.33m, c.Total);
        Assert.Equal(4000.00m, c.Impuestos.IvaTrasladado);
        Assert.Equal(2666.67m, c.Impuestos.IvaRetenido);
        Assert.Equal(2500.00m, c.Impuestos.IsrRetenido);
    }

    [Fact]
    public void Parse_ComplementoPago20_ExtraeDoctoRelacionadoYSaldos()
    {
        using var fs = File.OpenRead(GetFixturePath("pago_rep20_04.xml"));

        var result = _parser.Parse(fs, "pago_rep20_04.xml");

        Assert.True(result.EsExitoso);
        var c = result.Comprobante!;
        Assert.Equal(CfdiTipoComprobante.Pago, c.TipoDeComprobante);
        Assert.Equal(0m, c.Total);
        Assert.Single(c.Pagos);
        var pago = c.Pagos[0];
        Assert.Equal(10000.00m, pago.Monto);
        Assert.Single(pago.DoctosRelacionados);
        var dr = pago.DoctosRelacionados[0];
        Assert.Equal("22222222-2222-4222-8222-222222222222", dr.IdDocumento);
        Assert.Equal(1, dr.NumParcialidad);
        Assert.Equal(23833.33m, dr.ImpSaldoAnt);
        Assert.Equal(10000.00m, dr.ImpPagado);
        Assert.Equal(13833.33m, dr.ImpSaldoInsoluto);
        Assert.Equal(1678.32m, c.Impuestos.IvaTrasladado);
    }

    [Fact]
    public void Parse_Nomina12_ExtraeIsrRetenidoDesdeDeducciones()
    {
        using var fs = File.OpenRead(GetFixturePath("nomina_12_05.xml"));

        var result = _parser.Parse(fs, "nomina_12_05.xml");

        Assert.True(result.EsExitoso);
        var c = result.Comprobante!;
        Assert.Equal(CfdiTipoComprobante.Nomina, c.TipoDeComprobante);
        Assert.Equal(15000.00m, c.SubTotal);
        Assert.Equal(2150.50m, c.Descuento);
        Assert.Equal(12849.50m, c.Total);
        Assert.Equal(2150.50m, c.Impuestos.IsrRetenido);
    }

    [Fact]
    public void Parse_IntentoXxeConDtd_EsBloqueadoConCodigoXxe()
    {
        const string xxePayload = """
            <?xml version="1.0" encoding="utf-8"?>
            <!DOCTYPE foo [ <!ENTITY xxe SYSTEM "file:///etc/passwd"> ]>
            <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" Version="4.0" Fecha="2026-11-15T10:00:00" SubTotal="100" Total="116" TipoDeComprobante="I">
              <cfdi:Emisor Rfc="EKU9003173C9" Nombre="&xxe;" />
              <cfdi:Receptor Rfc="URE180429TM6" />
            </cfdi:Comprobante>
            """;

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xxePayload));

        var result = _parser.Parse(ms, "ataque_xxe.xml");

        Assert.False(result.EsExitoso);
        Assert.NotNull(result.Error);
        Assert.Equal("XXE_DTD_PROHIBIDO", result.Error!.CodigoError);
    }

    [Fact]
    public void Parse_XmlCorrupto_RetornaErrorEstructuralSinExcepcion()
    {
        using var ms = new MemoryStream(Encoding.UTF8.GetBytes("<cfdi:Comprobante><sin_cierre>"));

        var result = _parser.Parse(ms, "corrupto.xml");

        Assert.False(result.EsExitoso);
        Assert.Equal("XML_CORRUPTO", result.Error!.CodigoError);
    }

    [Fact]
    public void Parse_NoEsCfdi_RetornaErrorNoEsCfdi()
    {
        using var ms = new MemoryStream(Encoding.UTF8.GetBytes("<FacturaGenerica Total=\"100\"/>"));

        var result = _parser.Parse(ms, "ajeno.xml");

        Assert.False(result.EsExitoso);
        Assert.Equal("NO_ES_CFDI", result.Error!.CodigoError);
    }
}
