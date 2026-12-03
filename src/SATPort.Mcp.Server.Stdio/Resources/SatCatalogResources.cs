using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using ModelContextProtocol.Server;
using SATPort.Mcp.Domain.Catalogos;

namespace SATPort.Mcp.Server.Stdio.Resources;

[McpServerResourceType]
public sealed class SatCatalogResources
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    [McpServerResource(
        UriTemplate = "sat://catalogos/regimenes-fiscales",
        Name = "regimenes_fiscales",
        Title = "Catálogo SAT Regímenes Fiscales y Matriz UsoCFDI (CFDI 4.0)",
        MimeType = "application/json")]
    [Description(
        "Catálogo oficial vigente c_RegimenFiscal (19 claves) y matriz c_UsoCFDI (24 claves) ↔ RegimenFiscalReceptor " +
        "del Anexo 20 CFDI 4.0 del SAT (regla CFDI40161).")]
    public static string ObtenerRegimenesFiscales()
    {
        var payload = new
        {
            catalogo = "SAT CFDI 4.0 - c_RegimenFiscal y c_UsoCFDI (Anexo 20 vigente)",
            totalRegimenes = RegimenesFiscalesCatalogo.ObtenerTodosLosRegimenes().Count,
            totalUsosCfdi = RegimenesFiscalesCatalogo.ObtenerTodosLosUsosCfdi().Count,
            reglaValidacion = "CFDI40161: El campo UsoCFDI debe corresponder al tipo de persona y régimen fiscal del receptor.",
            regimenesFiscales = RegimenesFiscalesCatalogo.ObtenerTodosLosRegimenes(),
            usosCfdi = RegimenesFiscalesCatalogo.ObtenerTodosLosUsosCfdi()
        };

        return JsonSerializer.Serialize(payload, JsonOptions);
    }

    [McpServerResource(
        UriTemplate = "sat://catalogos/motivos-cancelacion",
        Name = "motivos_cancelacion",
        Title = "Catálogo SAT Motivos de Cancelación CFDI (Claves 01-04)",
        MimeType = "application/json")]
    [Description(
        "Catálogo oficial c_MotivoCancelacion del SAT (claves 01, 02, 03 y 04), reglas de sustitución de UUID " +
        "(FolioSustitucion + TipoRelacion='04'), plazos Art. 29-A CFF y aceptación del receptor vía Buzón Tributario.")]
    public static string ObtenerMotivosCancelacion()
    {
        var payload = new
        {
            catalogo = "SAT CFDI 4.0 - c_MotivoCancelacion",
            plazoLegalCff = MotivosCancelacionCatalogo.PlazoLegalCff,
            reglaAceptacionReceptor = MotivosCancelacionCatalogo.ReglaAceptacionReceptor,
            motivos = MotivosCancelacionCatalogo.ObtenerTodos()
        };

        return JsonSerializer.Serialize(payload, JsonOptions);
    }
}
