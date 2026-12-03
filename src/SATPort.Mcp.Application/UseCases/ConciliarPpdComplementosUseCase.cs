using System.Diagnostics;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Application.UseCases;

/// <summary>
/// Caso de uso de Sprint 2: cruza determinísticamente facturas recibidas tipo Ingreso (I) con
/// MetodoPago="PPD" dirigidas a <c>rfcReceptor</c> contra los nodos <c>pago20:DoctoRelacionado</c>
/// de los CFDI tipo Pago (P) del directorio autorizado, detectando faltantes de REP, pagos parciales,
/// liquidadas, sobrepagos, descuadres de saldo insoluto y complementos huérfanos.
/// </summary>
public sealed class ConciliarPpdComplementosUseCase(
    IDirectoryAccessGuard directoryAccessGuard,
    ICfdiFileReader fileReader,
    ICfdiParser parser)
{
    public const decimal ToleranciaSaldoSat = 0.01m;

    public ConciliacionPpdResultado Ejecutar(
        string rutaDirectorio,
        string rfcReceptor,
        CancellationToken cancellationToken = default)
    {
        var startTimestamp = Stopwatch.GetTimestamp();
        var normalizedDir = directoryAccessGuard.ValidateAndNormalizeDirectory(rutaDirectorio);

        if (string.IsNullOrWhiteSpace(rfcReceptor))
        {
            throw new ArgumentException("El RFC del receptor no puede estar vacío.", nameof(rfcReceptor));
        }

        var normalizedRfc = rfcReceptor.Trim().ToUpperInvariant();

        var uuidsVistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var facturasPpd = new Dictionary<string, CfdiComprobante>(StringComparer.OrdinalIgnoreCase);
        var pagosPorDocumento = new Dictionary<string, List<PagoMatch>>(StringComparer.OrdinalIgnoreCase);
        var erroresLectura = new List<ArchivoCfdiError>();
        var alertas = new List<AlertaConciliacionPpd>();
        var totalComplementosAnalizados = 0;

        fileReader.EnumerateXmlSources(
            normalizedDir,
            incluirSubcarpetas: true,
            onXmlStream: (archivo, stream) =>
            {
                var parseResult = parser.Parse(stream, archivo);
                if (!parseResult.EsExitoso || parseResult.Comprobante is null)
                {
                    erroresLectura.Add(parseResult.Error ?? new ArchivoCfdiError(
                        archivo,
                        "ERROR_DESCONOCIDO",
                        "Error inesperado al parsear XML durante conciliación PPD."));
                    return;
                }

                var cfdi = parseResult.Comprobante;
                if (!cfdi.TieneTimbreFiscal)
                {
                    erroresLectura.Add(new ArchivoCfdiError(
                        archivo,
                        "SIN_TIMBRE_FISCAL",
                        "El comprobante no tiene UUID y no puede conciliarse."));
                    return;
                }

                if (!uuidsVistos.Add(cfdi.Uuid!))
                {
                    erroresLectura.Add(new ArchivoCfdiError(
                        archivo,
                        "UUID_DUPLICADO",
                        $"UUID '{cfdi.Uuid}' duplicado omitido en la conciliación PPD."));
                    return;
                }

                if (cfdi.TipoDeComprobante == CfdiTipoComprobante.Ingreso &&
                    string.Equals(cfdi.MetodoPago, "PPD", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(cfdi.Receptor.Rfc, normalizedRfc, StringComparison.OrdinalIgnoreCase))
                {
                    facturasPpd[cfdi.Uuid!] = cfdi;
                }
                else if (cfdi.TipoDeComprobante == CfdiTipoComprobante.Pago &&
                         string.Equals(cfdi.Receptor.Rfc, normalizedRfc, StringComparison.OrdinalIgnoreCase))
                {
                    totalComplementosAnalizados++;
                    foreach (var pago in cfdi.Pagos)
                    {
                        foreach (var dr in pago.DoctosRelacionados)
                        {
                            if (!pagosPorDocumento.TryGetValue(dr.IdDocumento, out var lista))
                            {
                                lista = [];
                                pagosPorDocumento[dr.IdDocumento] = lista;
                            }

                            lista.Add(new PagoMatch(cfdi, pago, dr));
                        }
                    }
                }
            },
            onError: error => erroresLectura.Add(error),
            cancellationToken: cancellationToken);

        var sinComplemento = new List<FacturaPpdConciliadaItem>();
        var pagosParciales = new List<FacturaPpdConciliadaItem>();
        var liquidadas = new List<FacturaPpdConciliadaItem>();
        var conSobrepago = new List<FacturaPpdConciliadaItem>();

        decimal montoTotalFacturado = 0m;
        decimal montoTotalPagado = 0m;
        decimal montoTotalSaldoInsoluto = 0m;

        foreach (var factura in facturasPpd.Values.OrderBy(static f => f.Fecha).ThenBy(static f => f.Uuid, StringComparer.Ordinal))
        {
            var uuidFactura = factura.Uuid!;
            montoTotalFacturado += factura.Total;

            pagosPorDocumento.TryGetValue(uuidFactura, out var matches);
            var orderedMatches = matches is null
                ? []
                : matches
                    .OrderBy(static m => m.Docto.NumParcialidad ?? int.MaxValue)
                    .ThenBy(static m => m.Pago.FechaPago)
                    .ThenBy(static m => m.Rep.Uuid, StringComparer.Ordinal)
                    .ToList();

            var pagosItems = new List<PagoAplicadoItem>(orderedMatches.Count);
            decimal totalPagadoFactura = 0m;
            var tieneSaldoNegativo = false;
            var parcialidadesVistas = new HashSet<int>();
            PagoMatch? matchAnterior = null;

            for (var i = 0; i < orderedMatches.Count; i++)
            {
                var match = orderedMatches[i];
                var dr = match.Docto;
                var pago = match.Pago;
                var repUuid = match.Rep.Uuid!;

                totalPagadoFactura += dr.ImpPagado;

                if (dr.ImpPagado <= 0m)
                {
                    alertas.Add(new AlertaConciliacionPpd(
                        Codigo: "IMPORTE_PAGO_INVALIDO",
                        Severidad: "ERROR",
                        UuidFactura: uuidFactura,
                        UuidPago: repUuid,
                        Detalle: $"El complemento '{repUuid}' declara ImpPagado <= 0 ({dr.ImpPagado:0.00}) para la factura '{uuidFactura}'."));
                }

                if (dr.ImpSaldoInsoluto < 0m)
                {
                    tieneSaldoNegativo = true;
                }

                // 1. Cuadre de línea: ImpSaldoAnt - ImpPagado == ImpSaldoInsoluto
                var saldoEsperadoLinea = dr.ImpSaldoAnt - dr.ImpPagado;
                if (Math.Abs(saldoEsperadoLinea - dr.ImpSaldoInsoluto) > ToleranciaSaldoSat)
                {
                    alertas.Add(new AlertaConciliacionPpd(
                        Codigo: "DESCUADRE_SALDO_INSOLUTO",
                        Severidad: "ERROR",
                        UuidFactura: uuidFactura,
                        UuidPago: repUuid,
                        Detalle: $"Parcialidad {dr.NumParcialidad?.ToString() ?? "?"}: ImpSaldoAnt ({dr.ImpSaldoAnt:0.00}) - ImpPagado ({dr.ImpPagado:0.00}) = {saldoEsperadoLinea:0.00}, pero ImpSaldoInsoluto es {dr.ImpSaldoInsoluto:0.00}."));
                }

                // 2. Secuencia y continuidad de parcialidades
                if (dr.NumParcialidad is { } numParc)
                {
                    if (!parcialidadesVistas.Add(numParc))
                    {
                        alertas.Add(new AlertaConciliacionPpd(
                            Codigo: "SECUENCIA_PARCIALIDAD_INCONSISTENTE",
                            Severidad: "ERROR",
                            UuidFactura: uuidFactura,
                            UuidPago: repUuid,
                            Detalle: $"NumParcialidad={numParc} aparece duplicado en los complementos aplicados a '{uuidFactura}'."));
                    }

                    if (numParc == 1 && Math.Abs(dr.ImpSaldoAnt - factura.Total) > ToleranciaSaldoSat)
                    {
                        alertas.Add(new AlertaConciliacionPpd(
                            Codigo: "SECUENCIA_PARCIALIDAD_INCONSISTENTE",
                            Severidad: "ERROR",
                            UuidFactura: uuidFactura,
                            UuidPago: repUuid,
                            Detalle: $"En la parcialidad 1, ImpSaldoAnt ({dr.ImpSaldoAnt:0.00}) no coincide con el Total de la factura PPD ({factura.Total:0.00})."));
                    }

                    if (matchAnterior is not null)
                    {
                        var prevParc = matchAnterior.Docto.NumParcialidad;
                        if (prevParc.HasValue && numParc != prevParc.Value + 1)
                        {
                            alertas.Add(new AlertaConciliacionPpd(
                                Codigo: "SECUENCIA_PARCIALIDAD_INCONSISTENTE",
                                Severidad: "ADVERTENCIA",
                                UuidFactura: uuidFactura,
                                UuidPago: repUuid,
                                Detalle: $"Salto en secuencia de parcialidades para '{uuidFactura}': de parcialidad {prevParc.Value} a {numParc}."));
                        }

                        if (Math.Abs(dr.ImpSaldoAnt - matchAnterior.Docto.ImpSaldoInsoluto) > ToleranciaSaldoSat)
                        {
                            alertas.Add(new AlertaConciliacionPpd(
                                Codigo: "SECUENCIA_PARCIALIDAD_INCONSISTENTE",
                                Severidad: "ERROR",
                                UuidFactura: uuidFactura,
                                UuidPago: repUuid,
                                Detalle: $"ImpSaldoAnt ({dr.ImpSaldoAnt:0.00}) de parcialidad {numParc} no coincide con ImpSaldoInsoluto previo ({matchAnterior.Docto.ImpSaldoInsoluto:0.00})."));
                        }
                    }
                }

                // 3. Validaciones de moneda y EquivalenciaDR
                if (!string.Equals(dr.MonedaDr, factura.Moneda, StringComparison.OrdinalIgnoreCase))
                {
                    alertas.Add(new AlertaConciliacionPpd(
                        Codigo: "MONEDA_DR_INCONSISTENTE",
                        Severidad: "ADVERTENCIA",
                        UuidFactura: uuidFactura,
                        UuidPago: repUuid,
                        Detalle: $"MonedaDR ('{dr.MonedaDr}') difiere de la moneda de la factura PPD ('{factura.Moneda}')."));
                }

                var esMonedaExtranjera =
                    !string.Equals(dr.MonedaDr, "MXN", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(pago.MonedaP, "MXN", StringComparison.OrdinalIgnoreCase);

                if (!string.Equals(dr.MonedaDr, pago.MonedaP, StringComparison.OrdinalIgnoreCase))
                {
                    if (dr.EquivalenciaDr is null or <= 0m)
                    {
                        alertas.Add(new AlertaConciliacionPpd(
                            Codigo: "EQUIVALENCIA_DR_INVALIDA",
                            Severidad: "ERROR",
                            UuidFactura: uuidFactura,
                            UuidPago: repUuid,
                            Detalle: $"Pago multimoneda (MonedaP='{pago.MonedaP}', MonedaDR='{dr.MonedaDr}') requiere EquivalenciaDR > 0."));
                    }
                    else
                    {
                        alertas.Add(new AlertaConciliacionPpd(
                            Codigo: "PAGO_MONEDA_EXTRANJERA",
                            Severidad: "INFO",
                            UuidFactura: uuidFactura,
                            UuidPago: repUuid,
                            Detalle: $"Pago multimoneda aplicado: MonedaP='{pago.MonedaP}', MonedaDR='{dr.MonedaDr}', EquivalenciaDR={dr.EquivalenciaDr.Value:0.######}."));
                    }
                }
                else
                {
                    if (dr.EquivalenciaDr is not null && Math.Abs(dr.EquivalenciaDr.Value - 1m) > 0.000001m)
                    {
                        alertas.Add(new AlertaConciliacionPpd(
                            Codigo: "EQUIVALENCIA_DR_INVALIDA",
                            Severidad: "ADVERTENCIA",
                            UuidFactura: uuidFactura,
                            UuidPago: repUuid,
                            Detalle: $"MonedaP ('{pago.MonedaP}') y MonedaDR ('{dr.MonedaDr}') son iguales, pero EquivalenciaDR es {dr.EquivalenciaDr.Value:0.######} (se esperaba 1)."));
                    }

                    if (esMonedaExtranjera)
                    {
                        alertas.Add(new AlertaConciliacionPpd(
                            Codigo: "PAGO_MONEDA_EXTRANJERA",
                            Severidad: "INFO",
                            UuidFactura: uuidFactura,
                            UuidPago: repUuid,
                            Detalle: $"Pago en moneda extranjera aplicado: MonedaP='{pago.MonedaP}', MonedaDR='{dr.MonedaDr}', EquivalenciaDR={(dr.EquivalenciaDr ?? 1m):0.######}."));
                    }
                }

                pagosItems.Add(new PagoAplicadoItem(
                    UuidPago: repUuid,
                    ArchivoPago: match.Rep.ArchivoOrigen,
                    FechaPago: pago.FechaPago.ToString("yyyy-MM-ddTHH:mm:ss"),
                    FormaDePagoP: pago.FormaDePagoP,
                    MonedaP: pago.MonedaP,
                    MonedaDr: dr.MonedaDr,
                    NumParcialidad: dr.NumParcialidad,
                    ImpSaldoAnt: dr.ImpSaldoAnt,
                    ImpPagado: dr.ImpPagado,
                    ImpSaldoInsoluto: dr.ImpSaldoInsoluto,
                    EquivalenciaDr: dr.EquivalenciaDr));

                matchAnterior = match;
            }

            var saldoCalculado = factura.Total - totalPagadoFactura;
            decimal? ultimoSaldoReportado = orderedMatches.Count > 0
                ? orderedMatches[^1].Docto.ImpSaldoInsoluto
                : null;

            if (ultimoSaldoReportado.HasValue && Math.Abs(saldoCalculado - ultimoSaldoReportado.Value) > ToleranciaSaldoSat)
            {
                alertas.Add(new AlertaConciliacionPpd(
                    Codigo: "DESCUADRE_SALDO_ACUMULADO",
                    Severidad: "ERROR",
                    UuidFactura: uuidFactura,
                    UuidPago: orderedMatches[^1].Rep.Uuid,
                    Detalle: $"Saldo insoluto calculado ({saldoCalculado:0.00}) difiere del último ImpSaldoInsoluto reportado en REP ({ultimoSaldoReportado.Value:0.00})."));
            }

            string estado;
            if (orderedMatches.Count == 0)
            {
                estado = "SIN_REP";
                alertas.Add(new AlertaConciliacionPpd(
                    Codigo: "PPD_SIN_COMPLEMENTO",
                    Severidad: "ERROR",
                    UuidFactura: uuidFactura,
                    UuidPago: null,
                    Detalle: $"La factura PPD '{uuidFactura}' (Total={factura.Total:0.00}, IVA={factura.Impuestos.IvaTrasladado:0.00}) no tiene ningún Complemento de Pago (REP 2.0). Riesgo fiscal: no acreditamiento de IVA ni deducibilidad en flujo de efectivo sin REP."));
            }
            else if (totalPagadoFactura > factura.Total + ToleranciaSaldoSat || tieneSaldoNegativo)
            {
                estado = "SOBREPAGO";
                alertas.Add(new AlertaConciliacionPpd(
                    Codigo: "SOBREPAGO",
                    Severidad: "ERROR",
                    UuidFactura: uuidFactura,
                    UuidPago: orderedMatches[^1].Rep.Uuid,
                    Detalle: $"Sobrepago detectado en factura PPD '{uuidFactura}': TotalPagado ({totalPagadoFactura:0.00}) excede TotalFactura ({factura.Total:0.00}) o registra saldo insoluto negativo."));
            }
            else if (Math.Abs(saldoCalculado) <= ToleranciaSaldoSat)
            {
                estado = "LIQUIDADA";
                saldoCalculado = 0m;
            }
            else
            {
                estado = "PARCIAL";
            }

            montoTotalPagado += totalPagadoFactura;
            if (saldoCalculado > 0m)
            {
                montoTotalSaldoInsoluto += saldoCalculado;
            }

            var item = new FacturaPpdConciliadaItem(
                ArchivoFactura: factura.ArchivoOrigen,
                UuidFactura: uuidFactura,
                Serie: factura.Serie,
                Folio: factura.Folio,
                FechaFactura: factura.Fecha.ToString("yyyy-MM-ddTHH:mm:ss"),
                RfcEmisor: factura.Emisor.Rfc,
                RfcReceptor: factura.Receptor.Rfc,
                Moneda: factura.Moneda,
                TotalFactura: factura.Total,
                IvaTrasladadoFactura: factura.Impuestos.IvaTrasladado,
                TotalPagado: totalPagadoFactura,
                SaldoInsolutoCalculado: saldoCalculado,
                UltimoSaldoInsolutoReportado: ultimoSaldoReportado,
                NumeroComplementos: orderedMatches.Count,
                Estado: estado,
                PagosAplicados: pagosItems);

            switch (estado)
            {
                case "SIN_REP":
                    sinComplemento.Add(item);
                    break;
                case "PARCIAL":
                    pagosParciales.Add(item);
                    break;
                case "LIQUIDADA":
                    liquidadas.Add(item);
                    break;
                case "SOBREPAGO":
                    conSobrepago.Add(item);
                    break;
            }
        }

        // Complementos huérfanos: REP dirigido al receptor cuyo IdDocumento no está en la carpeta actual
        foreach (var (idDoc, matches) in pagosPorDocumento.OrderBy(static kv => kv.Key, StringComparer.Ordinal))
        {
            if (facturasPpd.ContainsKey(idDoc))
            {
                continue;
            }

            foreach (var match in matches)
            {
                alertas.Add(new AlertaConciliacionPpd(
                    Codigo: "COMPLEMENTO_HUERFANO",
                    Severidad: "ADVERTENCIA",
                    UuidFactura: idDoc,
                    UuidPago: match.Rep.Uuid,
                    Detalle: $"El complemento de pago '{match.Rep.Uuid}' referencia IdDocumento='{idDoc}' (ImpPagado={match.Docto.ImpPagado:0.00}), cuya factura PPD no existe en la carpeta analizada (puede corresponder a un periodo anterior)."));
            }
        }

        var elapsedMs = (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;

        return new ConciliacionPpdResultado(
            DirectorioAuditado: normalizedDir,
            RfcReceptor: normalizedRfc,
            TotalFacturasPpd: facturasPpd.Count,
            TotalSinComplemento: sinComplemento.Count,
            TotalPagosParciales: pagosParciales.Count,
            TotalLiquidadas: liquidadas.Count,
            TotalConSobrepago: conSobrepago.Count,
            TotalComplementosPagoAnalizados: totalComplementosAnalizados,
            MontoTotalFacturadoPpd: montoTotalFacturado,
            MontoTotalPagado: montoTotalPagado,
            MontoTotalSaldoInsoluto: montoTotalSaldoInsoluto,
            FacturasSinComplemento: sinComplemento,
            FacturasPagoParcial: pagosParciales,
            FacturasLiquidadas: liquidadas,
            FacturasConSobrepago: conSobrepago,
            Alertas: alertas,
            ErroresLectura: erroresLectura,
            TiempoProcesamientoMs: elapsedMs);
    }

    private sealed record PagoMatch(
        CfdiComprobante Rep,
        CfdiPagoResumen Pago,
        CfdiPagoDoctoRelacionado Docto);
}
