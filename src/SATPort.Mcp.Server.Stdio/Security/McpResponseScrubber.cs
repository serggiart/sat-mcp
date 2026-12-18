using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Server.Stdio.Security;

internal static class McpResponseScrubber
{
    public static AuditoriaCarpetaResultado Scrub(
        AuditoriaCarpetaResultado resultado,
        ISensitiveDataPseudonymizer? pseudonymizer,
        params string?[] extraRfcs)
    {
        if (pseudonymizer is null || !pseudonymizer.IsEnabled)
        {
            return resultado;
        }

        var known = BuildKnownReplacements(pseudonymizer, extraRfcs);
        if (!string.IsNullOrWhiteSpace(resultado.RfcContribuyenteFiltrado))
        {
            known[resultado.RfcContribuyenteFiltrado] = pseudonymizer.PseudonymizeRfc(resultado.RfcContribuyenteFiltrado);
        }

        var comprobantes = resultado.Comprobantes.Select(c =>
        {
            var emisor = pseudonymizer.PseudonymizeRfc(c.RfcEmisor);
            var receptor = pseudonymizer.PseudonymizeRfc(c.RfcReceptor);
            known.TryAdd(c.RfcEmisor, emisor);
            known.TryAdd(c.RfcReceptor, receptor);

            return c with
            {
                RfcEmisor = emisor,
                RfcReceptor = receptor
            };
        }).ToArray();

        var errores = resultado.Errores.Select(e => e with
        {
            Detalle = pseudonymizer.ScrubFreeText(e.Detalle, known)
        }).ToArray();

        return resultado with
        {
            RfcContribuyenteFiltrado = pseudonymizer.PseudonymizeRfc(resultado.RfcContribuyenteFiltrado),
            Comprobantes = comprobantes,
            Errores = errores
        };
    }

    public static ValidacionCoherenciaResultado Scrub(
        ValidacionCoherenciaResultado resultado,
        ISensitiveDataPseudonymizer? pseudonymizer)
    {
        if (pseudonymizer is null || !pseudonymizer.IsEnabled)
        {
            return resultado;
        }

        var known = BuildKnownReplacements(pseudonymizer);
        var emisor = pseudonymizer.PseudonymizeRfc(resultado.RfcEmisor);
        var receptor = pseudonymizer.PseudonymizeRfc(resultado.RfcReceptor);
        if (!string.IsNullOrWhiteSpace(resultado.RfcEmisor))
        {
            known[resultado.RfcEmisor] = emisor;
        }

        if (!string.IsNullOrWhiteSpace(resultado.RfcReceptor))
        {
            known[resultado.RfcReceptor] = receptor;
        }

        var hallazgos = resultado.Hallazgos.Select(h => h with
        {
            Detalle = pseudonymizer.ScrubFreeText(h.Detalle, known)
        }).ToArray();

        return resultado with
        {
            RfcEmisor = emisor,
            RfcReceptor = receptor,
            Hallazgos = hallazgos
        };
    }

    public static ValidacionCoherenciaLoteResultado Scrub(
        ValidacionCoherenciaLoteResultado lote,
        ISensitiveDataPseudonymizer? pseudonymizer)
    {
        if (pseudonymizer is null || !pseudonymizer.IsEnabled)
        {
            return lote;
        }

        return lote with
        {
            Resultados = lote.Resultados.Select(r => Scrub(r, pseudonymizer)).ToArray()
        };
    }

    public static ConciliacionPpdResultado Scrub(
        ConciliacionPpdResultado resultado,
        ISensitiveDataPseudonymizer? pseudonymizer,
        params string?[] extraRfcs)
    {
        if (pseudonymizer is null || !pseudonymizer.IsEnabled)
        {
            return resultado;
        }

        var known = BuildKnownReplacements(pseudonymizer, extraRfcs);
        var rfcReceptor = pseudonymizer.PseudonymizeRfc(resultado.RfcReceptor);
        if (!string.IsNullOrWhiteSpace(resultado.RfcReceptor))
        {
            known[resultado.RfcReceptor] = rfcReceptor;
        }

        FacturaPpdConciliadaItem ScrubItem(FacturaPpdConciliadaItem item)
        {
            var emisor = pseudonymizer.PseudonymizeRfc(item.RfcEmisor);
            var receptor = pseudonymizer.PseudonymizeRfc(item.RfcReceptor);
            known.TryAdd(item.RfcEmisor, emisor);
            known.TryAdd(item.RfcReceptor, receptor);

            return item with
            {
                RfcEmisor = emisor,
                RfcReceptor = receptor
            };
        }

        var sinComp = resultado.FacturasSinComplemento.Select(ScrubItem).ToArray();
        var parciales = resultado.FacturasPagoParcial.Select(ScrubItem).ToArray();
        var liquidadas = resultado.FacturasLiquidadas.Select(ScrubItem).ToArray();
        var sobrepago = resultado.FacturasConSobrepago.Select(ScrubItem).ToArray();

        var alertas = resultado.Alertas.Select(a => a with
        {
            Detalle = pseudonymizer.ScrubFreeText(a.Detalle, known)
        }).ToArray();

        var errores = resultado.ErroresLectura.Select(e => e with
        {
            Detalle = pseudonymizer.ScrubFreeText(e.Detalle, known)
        }).ToArray();

        return resultado with
        {
            RfcReceptor = rfcReceptor,
            FacturasSinComplemento = sinComp,
            FacturasPagoParcial = parciales,
            FacturasLiquidadas = liquidadas,
            FacturasConSobrepago = sobrepago,
            Alertas = alertas,
            ErroresLectura = errores
        };
    }

    public static EstatusSatResultado Scrub(
        EstatusSatResultado resultado,
        ISensitiveDataPseudonymizer? pseudonymizer,
        params string?[] extraRfcs)
    {
        if (pseudonymizer is null || !pseudonymizer.IsEnabled)
        {
            return resultado;
        }

        var known = BuildKnownReplacements(pseudonymizer, extraRfcs);
        var emisor = pseudonymizer.PseudonymizeRfc(resultado.RfcEmisor);
        var receptor = pseudonymizer.PseudonymizeRfc(resultado.RfcReceptor);
        if (!string.IsNullOrWhiteSpace(resultado.RfcEmisor))
        {
            known[resultado.RfcEmisor] = emisor;
        }

        if (!string.IsNullOrWhiteSpace(resultado.RfcReceptor))
        {
            known[resultado.RfcReceptor] = receptor;
        }

        var expresion = VerificarEstatusSatUseCase.ConstruirExpresionImpresa(
            emisor,
            receptor,
            resultado.Total,
            resultado.Uuid);

        return resultado with
        {
            RfcEmisor = emisor,
            RfcReceptor = receptor,
            ExpresionImpresa = expresion,
            MensajeError = pseudonymizer.ScrubFreeText(resultado.MensajeError, known)
        };
    }

    public static EstatusSatLoteResultado Scrub(
        EstatusSatLoteResultado lote,
        ISensitiveDataPseudonymizer? pseudonymizer)
    {
        if (pseudonymizer is null || !pseudonymizer.IsEnabled)
        {
            return lote;
        }

        var known = BuildKnownReplacements(pseudonymizer);
        var resultados = lote.Resultados.Select(r =>
        {
            var scrubbed = Scrub(r, pseudonymizer);
            if (!string.IsNullOrWhiteSpace(r.RfcEmisor))
            {
                known.TryAdd(r.RfcEmisor, scrubbed.RfcEmisor);
            }

            if (!string.IsNullOrWhiteSpace(r.RfcReceptor))
            {
                known.TryAdd(r.RfcReceptor, scrubbed.RfcReceptor);
            }

            return scrubbed;
        }).ToArray();

        var errores = lote.ErroresLectura.Select(e => e with
        {
            Detalle = pseudonymizer.ScrubFreeText(e.Detalle, known)
        }).ToArray();

        return lote with
        {
            Resultados = resultados,
            ErroresLectura = errores
        };
    }

    public static CruceListasSatResultado Scrub(
        CruceListasSatResultado resultado,
        ISensitiveDataPseudonymizer? pseudonymizer,
        IReadOnlyList<string>? extraRfcs = null)
    {
        if (pseudonymizer is null || !pseudonymizer.IsEnabled)
        {
            return resultado;
        }

        var known = BuildKnownReplacements(pseudonymizer, extraRfcs?.ToArray() ?? []);
        var coincidencias = resultado.Coincidencias.Select(c =>
        {
            var pseudoRfc = pseudonymizer.PseudonymizeRfc(c.Rfc);
            var pseudoNombre = pseudonymizer.PseudonymizeName(c.NombreEnLista);
            if (!string.IsNullOrWhiteSpace(c.Rfc))
            {
                known.TryAdd(c.Rfc, pseudoRfc);
            }

            if (!string.IsNullOrWhiteSpace(c.NombreEnLista))
            {
                known.TryAdd(c.NombreEnLista, pseudoNombre!);
            }

            return c with
            {
                Rfc = pseudoRfc,
                NombreEnLista = pseudoNombre,
                DetalleFiscal = pseudonymizer.ScrubFreeText(c.DetalleFiscal, known)
            };
        }).ToArray();

        var errores = resultado.ErroresLectura.Select(e => e with
        {
            Detalle = pseudonymizer.ScrubFreeText(e.Detalle, known)
        }).ToArray();

        return resultado with
        {
            Coincidencias = coincidencias,
            ErroresLectura = errores
        };
    }

    public static string ScrubExceptionMessage(
        string message,
        ISensitiveDataPseudonymizer? pseudonymizer,
        params string?[] extraRfcs)
    {
        if (pseudonymizer is null || !pseudonymizer.IsEnabled)
        {
            return message;
        }

        var known = BuildKnownReplacements(pseudonymizer, extraRfcs);
        return pseudonymizer.ScrubFreeText(message, known);
    }

    private static Dictionary<string, string> BuildKnownReplacements(
        ISensitiveDataPseudonymizer pseudonymizer,
        params string?[] extraRfcs)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rfc in extraRfcs)
        {
            if (!string.IsNullOrWhiteSpace(rfc))
            {
                var trimmed = rfc.Trim();
                map.TryAdd(trimmed, pseudonymizer.PseudonymizeRfc(trimmed));
            }
        }

        return map;
    }
}
