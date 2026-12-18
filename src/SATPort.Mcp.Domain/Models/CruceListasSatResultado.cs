namespace SATPort.Mcp.Domain.Models;

public sealed record RegistroArt69B(
    string Rfc,
    string NombreContribuyente,
    string Situacion,
    string? OficioPresuncion,
    string? PublicacionSatPresuntos,
    string? PublicacionDofPresuntos,
    string? OficioDesvirtuados,
    string? OficioDefinitivos,
    string? PublicacionSatDefinitivos,
    string? PublicacionDofDefinitivos,
    string? OficioSentenciaFavorable);

public sealed record RegistroArt69(
    string Rfc,
    string RazonSocial,
    string? TipoPersona,
    string Supuesto,
    string? FechaPublicacion,
    string? EntidadFederativa);

public sealed record CoincidenciaListaSat(
    string Rfc,
    string? NombreEnLista,
    string FuenteLista,
    string EstatusOSupuesto,
    string Severidad,
    string DetalleFiscal,
    int CantidadCfdisAsociados,
    decimal MontoTotalExpuesto,
    IReadOnlyList<string> RolesEnCfdis,
    IReadOnlyList<string> UuidsAsociados);

public sealed record CruceListasSatResultado(
    string? RutaOrigenCfdi,
    string? RutaCsvArt69B,
    string? RutaCsvArt69,
    int TotalRegistrosArt69BCargados,
    int TotalRegistrosArt69Cargados,
    int TotalRfcsEvaluados,
    int TotalCoincidencias,
    int TotalAlertasCriticas,
    int TotalAlertasAltas,
    int TotalAlertasMedias,
    int TotalAlertasInformativas,
    long TiempoProcesamientoMs,
    IReadOnlyList<CoincidenciaListaSat> Coincidencias,
    IReadOnlyList<ArchivoCfdiError> ErroresLectura,
    IReadOnlyList<string>? RutasCsvArt69 = null);
