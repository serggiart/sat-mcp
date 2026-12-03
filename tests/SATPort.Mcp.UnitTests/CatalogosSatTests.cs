using SATPort.Mcp.Domain.Catalogos;

namespace SATPort.Mcp.UnitTests;

public sealed class CatalogosSatTests
{
    [Fact]
    public void RegimenesFiscales_ContieneExactamenteLas19ClavesVigentesSat()
    {
        var regimenes = RegimenesFiscalesCatalogo.ObtenerTodosLosRegimenes();

        Assert.Equal(19, regimenes.Count);
        Assert.True(RegimenesFiscalesCatalogo.TryGetRegimen("601", out var r601));
        Assert.False(r601!.AplicaPersonaFisica);
        Assert.True(r601.AplicaPersonaMoral);

        Assert.True(RegimenesFiscalesCatalogo.TryGetRegimen("626", out var r626));
        Assert.True(r626!.AplicaPersonaFisica);
        Assert.True(r626.AplicaPersonaMoral);

        Assert.False(RegimenesFiscalesCatalogo.TryGetRegimen("999", out _));
        Assert.False(RegimenesFiscalesCatalogo.TryGetRegimen(null, out _));
    }

    [Fact]
    public void UsosCfdi_ContieneExactamenteLas24ClavesVigentesSat()
    {
        var usos = RegimenesFiscalesCatalogo.ObtenerTodosLosUsosCfdi();

        Assert.Equal(24, usos.Count);
        Assert.True(RegimenesFiscalesCatalogo.TryGetUsoCfdi("G03", out _));
        Assert.True(RegimenesFiscalesCatalogo.TryGetUsoCfdi("CN01", out _));
        Assert.True(RegimenesFiscalesCatalogo.TryGetUsoCfdi("CP01", out _));
        Assert.False(RegimenesFiscalesCatalogo.TryGetUsoCfdi("P01", out _)); // P01 derogado en CFDI 4.0
    }

    [Theory]
    [InlineData("G03", "601", true)]
    [InlineData("G03", "612", true)]
    [InlineData("G03", "626", true)]
    [InlineData("G03", "605", false)] // Sueldos y salarios no puede usar G03
    [InlineData("G02", "616", true)]  // G02 sí permite 616 (Sin obligaciones fiscales)
    [InlineData("G03", "616", false)] // G03 no permite 616
    [InlineData("D01", "605", true)]  // Deducción personal válida PF Sueldos
    [InlineData("D01", "612", true)]  // Deducción personal válida PF Actividad Empresarial
    [InlineData("D01", "626", false)] // RESICO NO tiene deducciones personales D01-D10
    [InlineData("D01", "621", false)] // RIF NO tiene deducciones personales D01-D10
    [InlineData("D01", "601", false)] // PM NO tiene deducciones personales D01-D10
    [InlineData("D10", "625", true)]  // Plataformas Tecnológicas sí permite D10
    [InlineData("CN01", "605", true)] // Nómina solo 605
    [InlineData("CN01", "612", false)]
    [InlineData("CP01", "601", true)] // Pagos universal (19 regímenes)
    [InlineData("CP01", "616", true)]
    [InlineData("S01", "610", true)]  // Sin efectos fiscales universal
    [InlineData("I04", "626", true)]
    [InlineData("I04", "605", false)]
    public void MatrizUsoCfdiRegimen_AplicaReglaCfdi40161ConExactitud(string usoCfdi, string regimen, bool esperado)
    {
        var resultado = RegimenesFiscalesCatalogo.EsUsoCfdiPermitidoParaRegimen(usoCfdi, regimen);
        Assert.Equal(esperado, resultado);
    }

    [Theory]
    [InlineData("URE180429TM6", "601", true)]  // 12 chars PM + régimen PM
    [InlineData("URE180429TM6", "612", false)] // 12 chars PM + régimen solo PF
    [InlineData("GODE561231GR8", "612", true)] // 13 chars PF + régimen PF
    [InlineData("GODE561231GR8", "601", false)] // 13 chars PF + régimen solo PM
    [InlineData("GODE561231GR8", "626", true)] // RESICO aplica a PF y PM
    [InlineData("URE180429TM6", "626", true)]
    [InlineData("XAXX010101000", "616", true)] // Genérico exento
    [InlineData("XEXX010101000", "616", true)] // Extranjero exento
    public void EsTipoPersonaCompatibleConRfc_ValidaLongitudVsRegimen(string rfc, string regimen, bool esperado)
    {
        Assert.Equal(esperado, RegimenesFiscalesCatalogo.EsTipoPersonaCompatibleConRfc(rfc, regimen));
    }

    [Fact]
    public void MotivosCancelacion_ContieneClaves01A04YReglaSustitucionSoloEn01()
    {
        var motivos = MotivosCancelacionCatalogo.ObtenerTodos();

        Assert.Equal(4, motivos.Count);
        Assert.True(MotivosCancelacionCatalogo.RequiereUuidSustitucion("01"));
        Assert.False(MotivosCancelacionCatalogo.RequiereUuidSustitucion("02"));
        Assert.False(MotivosCancelacionCatalogo.RequiereUuidSustitucion("03"));
        Assert.False(MotivosCancelacionCatalogo.RequiereUuidSustitucion("04"));
        Assert.False(MotivosCancelacionCatalogo.RequiereUuidSustitucion("99"));

        Assert.True(MotivosCancelacionCatalogo.TryGetMotivo("01", out var m01));
        Assert.Contains("TipoRelacion=\"04\"", m01!.FlujoRecomendado, StringComparison.Ordinal);
    }

    [Fact]
    public void RecursosYPromptsMcp_GeneranJsonValidoYPlantillaCierreMensualIva()
    {
        var regJson = SATPort.Mcp.Server.Stdio.Resources.SatCatalogResources.ObtenerRegimenesFiscales();
        Assert.Contains("\"totalRegimenes\": 19", regJson, StringComparison.Ordinal);
        Assert.Contains("\"totalUsosCfdi\": 24", regJson, StringComparison.Ordinal);

        var motJson = SATPort.Mcp.Server.Stdio.Resources.SatCatalogResources.ObtenerMotivosCancelacion();
        Assert.Contains("Art. 29-A CFF", motJson, StringComparison.Ordinal);
        Assert.Contains("\"clave\": \"01\"", motJson, StringComparison.Ordinal);

        var prompt = SATPort.Mcp.Server.Stdio.Prompts.SatAuditPrompts.CierreMensualIva("/cfdis", "ure180429tm6", "2026-11");
        Assert.Contains("URE180429TM6", prompt, StringComparison.Ordinal);
        Assert.Contains("auditar_carpeta_cfdi", prompt, StringComparison.Ordinal);
        Assert.Contains("conciliar_ppd_complementos", prompt, StringComparison.Ordinal);
        Assert.Contains("verificar_estatus_sat", prompt, StringComparison.Ordinal);
        Assert.Contains("LIVA Art. 1-B", prompt, StringComparison.Ordinal);
    }
}
