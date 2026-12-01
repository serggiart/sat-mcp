using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Application.Abstractions;

public sealed record CfdiParseResult(
    CfdiComprobante? Comprobante,
    ArchivoCfdiError? Error)
{
    public bool EsExitoso => Comprobante is not null && Error is null;

    public static CfdiParseResult Ok(CfdiComprobante comprobante) => new(comprobante, null);

    public static CfdiParseResult Fail(string archivo, string codigoError, string detalle) =>
        new(null, new ArchivoCfdiError(archivo, codigoError, detalle));
}

public interface ICfdiParser
{
    CfdiParseResult Parse(Stream xmlStream, string archivoOrigen);
}
