namespace SATPort.Mcp.Domain.Models;

/// <summary>
/// Clasificación oficial del atributo TipoDeComprobante en el Anexo 20 del SAT (CFDI 4.0).
/// </summary>
public enum CfdiTipoComprobante
{
    Desconocido = 0,
    Ingreso = 1,
    Egreso = 2,
    Traslado = 3,
    Nomina = 4,
    Pago = 5
}

public static class CfdiTipoComprobanteExtensions
{
    public static CfdiTipoComprobante Parse(ReadOnlySpan<char> raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.Length != 1)
        {
            return CfdiTipoComprobante.Desconocido;
        }

        return char.ToUpperInvariant(trimmed[0]) switch
        {
            'I' => CfdiTipoComprobante.Ingreso,
            'E' => CfdiTipoComprobante.Egreso,
            'T' => CfdiTipoComprobante.Traslado,
            'N' => CfdiTipoComprobante.Nomina,
            'P' => CfdiTipoComprobante.Pago,
            _ => CfdiTipoComprobante.Desconocido
        };
    }

    public static string ToSatCode(this CfdiTipoComprobante tipo) => tipo switch
    {
        CfdiTipoComprobante.Ingreso => "I",
        CfdiTipoComprobante.Egreso => "E",
        CfdiTipoComprobante.Traslado => "T",
        CfdiTipoComprobante.Nomina => "N",
        CfdiTipoComprobante.Pago => "P",
        _ => "?"
    };

    public static string ToDescripcion(this CfdiTipoComprobante tipo) => tipo switch
    {
        CfdiTipoComprobante.Ingreso => "Ingreso",
        CfdiTipoComprobante.Egreso => "Egreso",
        CfdiTipoComprobante.Traslado => "Traslado",
        CfdiTipoComprobante.Nomina => "Nómina",
        CfdiTipoComprobante.Pago => "Pago (REP)",
        _ => "Desconocido"
    };
}
