namespace SATPort.Mcp.Domain.Catalogos;

public sealed record MotivoCancelacionInfo(
    string Clave,
    string Descripcion,
    bool RequiereFolioSustitucion,
    string CuandoAplica,
    string FlujoRecomendado,
    string RiesgoFiscal);

/// <summary>
/// Catálogo oficial SAT <c>c_MotivoCancelacion</c> (claves 01 a 04) y lineamientos CFF Art. 29-A / Art. 17-H Bis.
/// </summary>
public static class MotivosCancelacionCatalogo
{
    public const string PlazoLegalCff =
        "Art. 29-A CFF: los CFDI solo pueden cancelarse a más tardar en el mes en que se deba presentar la declaración anual de ISR del ejercicio (marzo para Personas Morales, abril para Personas Físicas; nómina con facilidad RMF hasta fin de febrero).";

    public const string ReglaAceptacionReceptor =
        "El receptor tiene 3 días hábiles vía Buzón Tributario para aceptar o rechazar la solicitud; sin respuesta opera aceptación tácita. Excepciones sin aceptación: monto <= $1,000 MXN, dentro del día hábil siguiente a la emisión, CFDI de Nómina (N), Egreso (E), Traslado (T), o emitidos a público en general (XAXX010101000) / extranjero (XEXX010101000).";

    private static readonly IReadOnlyList<MotivoCancelacionInfo> MotivosLista =
    [
        new(
            Clave: "01",
            Descripcion: "Comprobante emitido con errores con relación",
            RequiereFolioSustitucion: true,
            CuandoAplica: "Cuando la operación sí se realizó pero el CFDI contiene un error en clave de producto, valor unitario, descuento, forma/método de pago o datos fiscales y debe reexpedirse vinculado al comprobante original.",
            FlujoRecomendado: "1) Emitir primero el nuevo CFDI correcto incluyendo nodo cfdi:CfdiRelacionados con TipoRelacion=\"04\" (Sustitución de los CFDI previos) apuntando al UUID con error. 2) Solicitar la cancelación del UUID original con motivo \"01\" indicando el UUID sustituto en FolioSustitucion.",
            RiesgoFiscal: "Cancelar antes de emitir el sustituto o sin FolioSustitucion genera rechazo en el portal/PAC y puede provocar duplicidad de ingresos acumulados o pérdida de trazabilidad de la deducción e IVA acreditable (Art. 29-A y 17-H Bis CFF)."),
        new(
            Clave: "02",
            Descripcion: "Comprobante emitido con errores sin relación",
            RequiereFolioSustitucion: false,
            CuandoAplica: "Cuando el comprobante se emitió con error (por ejemplo, RFC del receptor incorrecto) y no requiere vincularse a un CFDI sustituto mediante FolioSustitucion.",
            FlujoRecomendado: "Solicitar la cancelación con motivo \"02\" (sin FolioSustitucion) y, si procede, emitir un nuevo CFDI correcto al receptor que corresponda.",
            RiesgoFiscal: "Usar motivo \"02\" indebidamente cuando existe un CFDI sustituto con TipoRelacion=\"04\" rompe la trazabilidad ante revisiones electrónicas del SAT y puede detonar cartas invitación por diferencias en ingresos o IVA."),
        new(
            Clave: "03",
            Descripcion: "No se llevó a cabo la operación",
            RequiereFolioSustitucion: false,
            CuandoAplica: "Cuando se facturó una operación que finalmente no se concretó ni generó flujo de efectivo o contraprestación.",
            FlujoRecomendado: "Solicitar la cancelación con motivo \"03\" sin FolioSustitucion y conservar soporte documental (correos, cancelación de pedido o evidencia de no cobro) ante eventual requerimiento del SAT.",
            RiesgoFiscal: "Cancelar con motivo \"03\" facturas que sí fueron cobradas o deducidas por el receptor expone a ambos contribuyentes a rechazo de deducciones, ajuste de IVA acreditable y restricción temporal del CSD (Art. 17-H Bis CFF)."),
        new(
            Clave: "04",
            Descripcion: "Operación nominativa relacionada en una factura global",
            RequiereFolioSustitucion: false,
            CuandoAplica: "Cuando una venta al público en general incluida en una factura global (RFC XAXX010101000) es solicitada posteriormente como factura nominativa por el cliente.",
            FlujoRecomendado: "1) Cancelar la factura global con motivo \"04\". 2) Reexpedir la factura global sin la operación nominativa. 3) Emitir el CFDI nominativo al RFC del cliente.",
            RiesgoFiscal: "Emitir la factura nominativa sin cancelar y reexpedir la factura global duplica ingresos declarados e IVA trasladado ante el SAT.")
    ];

    private static readonly Dictionary<string, MotivoCancelacionInfo> MotivosPorClave =
        MotivosLista.ToDictionary(static m => m.Clave, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<MotivoCancelacionInfo> ObtenerTodos() => MotivosLista;

    public static bool TryGetMotivo(string? clave, out MotivoCancelacionInfo? motivo)
    {
        if (string.IsNullOrWhiteSpace(clave))
        {
            motivo = null;
            return false;
        }

        return MotivosPorClave.TryGetValue(clave.Trim(), out motivo);
    }

    public static bool RequiereUuidSustitucion(string? clave) =>
        TryGetMotivo(clave, out var motivo) && motivo is not null && motivo.RequiereFolioSustitucion;
}
