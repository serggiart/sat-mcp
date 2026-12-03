using System.Globalization;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Application.UseCases;

/// <summary>
/// Caso de uso de Sprint 2: valida parámetros fiscales, construye la expresión impresa estándar
/// del SAT y delega la consulta SOAP síncrona a <see cref="ISatConsultaClient"/>.
/// </summary>
public sealed class VerificarEstatusSatUseCase(ISatConsultaClient satConsultaClient)
{
    public Task<EstatusSatResultado> EjecutarAsync(
        string uuid,
        string rfcEmisor,
        string rfcReceptor,
        decimal total,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(uuid) || !Guid.TryParse(uuid.Trim(), out var parsedGuid))
        {
            throw new ArgumentException(
                $"El UUID proporcionado no tiene un formato válido (36 caracteres): '{uuid}'.",
                nameof(uuid));
        }

        var normalizedUuid = parsedGuid.ToString("D").ToUpperInvariant();
        var normalizedEmisor = NormalizeAndValidateRfc(rfcEmisor, nameof(rfcEmisor));
        var normalizedReceptor = NormalizeAndValidateRfc(rfcReceptor, nameof(rfcReceptor));

        if (total < 0m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(total),
                total,
                "El monto total del comprobante no puede ser negativo.");
        }

        var expresionImpresa = ConstruirExpresionImpresa(
            normalizedEmisor,
            normalizedReceptor,
            total,
            normalizedUuid);

        return satConsultaClient.ConsultarEstatusAsync(
            normalizedUuid,
            normalizedEmisor,
            normalizedReceptor,
            total,
            expresionImpresa,
            cancellationToken);
    }

    /// <summary>
    /// Construye la expresión impresa estándar SAT (<c>?re=...&amp;rr=...&amp;tt=...&amp;id=...</c>).
    /// Si un RFC contiene el carácter '&amp;', se escapa a '&amp;amp;' para preservar el delimitador
    /// de parámetros conforme a las reglas del servicio WCF del SAT.
    /// </summary>
    public static string ConstruirExpresionImpresa(
        string rfcEmisor,
        string rfcReceptor,
        decimal total,
        string uuid)
    {
        var re = rfcEmisor.Trim().ToUpperInvariant().Replace("&", "&amp;", StringComparison.Ordinal);
        var rr = rfcReceptor.Trim().ToUpperInvariant().Replace("&", "&amp;", StringComparison.Ordinal);
        var tt = FormatearTotalSat(total);
        var id = uuid.Trim().ToUpperInvariant();

        return $"?re={re}&rr={rr}&tt={tt}&id={id}";
    }

    /// <summary>
    /// Formatea el total decimal con <see cref="CultureInfo.InvariantCulture"/> (hasta 6 decimales,
    /// sin notación científica). Si es cero devuelve "0".
    /// </summary>
    public static string FormatearTotalSat(decimal total)
    {
        if (total == 0m)
        {
            return "0";
        }

        return total.ToString("0.00####", CultureInfo.InvariantCulture);
    }

    private static string NormalizeAndValidateRfc(string rfc, string paramName)
    {
        if (string.IsNullOrWhiteSpace(rfc))
        {
            throw new ArgumentException("El RFC no puede estar vacío.", paramName);
        }

        var normalized = rfc.Trim().ToUpperInvariant();
        if (normalized.Length is < 12 or > 13)
        {
            throw new ArgumentException(
                $"El RFC '{normalized}' debe tener 12 (Persona Moral) o 13 (Persona Física) caracteres.",
                paramName);
        }

        return normalized;
    }
}
