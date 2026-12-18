using System.Diagnostics;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Domain.Catalogos;
using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Application.UseCases;

/// <summary>
/// Caso de uso de Sprint 2: audita determinísticamente las reglas de negocio del Anexo 20 (CFDI 4.0)
/// sobre un archivo XML individual autorizado, incluyendo matriz UsoCFDI ↔ RegimenFiscalReceptor,
/// PUE/PPD vs FormaPago, coherencia por tipo de comprobante y cuadre aritmético en decimal exacto.
/// </summary>
public sealed class ValidarCoherenciaFiscalUseCase(
    IDirectoryAccessGuard directoryAccessGuard,
    ICfdiParser parser,
    ICfdiFileReader? fileReader = null)
{
    public const decimal ToleranciaRedondeoSat = 0.01m;

    public ValidacionCoherenciaResultado Ejecutar(string rutaArchivoXml)
    {
        var normalizedFile = directoryAccessGuard.ValidateAndNormalizeFile(rutaArchivoXml);

        using var stream = new FileStream(
            normalizedFile,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 16_384,
            FileOptions.SequentialScan);

        var parseResult = parser.Parse(stream, normalizedFile);
        return ConstruirResultadoDesdeParseo(parseResult, normalizedFile);
    }

    /// <summary>
    /// Valida determinísticamente la coherencia fiscal (Anexo 20) de un lote de CFDIs contenido en
    /// un directorio autorizado, un archivo .zip autorizado o un archivo .xml individual.
    /// </summary>
    public ValidacionCoherenciaLoteResultado EjecutarLote(
        string rutaObjetivo,
        bool incluirSubcarpetas = true,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rutaObjetivo))
        {
            throw new ArgumentException("La ruta del archivo, ZIP o directorio no puede estar vacía.", nameof(rutaObjetivo));
        }

        var sw = Stopwatch.StartNew();
        var resultados = new List<ValidacionCoherenciaResultado>();
        string rutaNormalizada;

        // Validar como directorio primero garantiza que UnauthorizedAccessException (Path Traversal)
        // se lance antes de sondear la existencia de archivos fuera de SATPORT_ALLOWED_DIRECTORIES.
        try
        {
            rutaNormalizada = directoryAccessGuard.ValidateAndNormalizeDirectory(rutaObjetivo);
            var reader = fileReader ?? throw new InvalidOperationException(
                "No se configuró ICfdiFileReader para validar directorios o archivos ZIP.");

            reader.EnumerateXmlSources(
                rutaNormalizada,
                incluirSubcarpetas,
                onXmlStream: (displayName, stream) =>
                {
                    var parseResult = parser.Parse(stream, displayName);
                    resultados.Add(ConstruirResultadoDesdeParseo(parseResult, displayName));
                },
                onError: err => resultados.Add(ConstruirResultadoError(err)),
                cancellationToken: cancellationToken);
        }
        catch (DirectoryNotFoundException)
        {
            rutaNormalizada = directoryAccessGuard.ValidateAndNormalizeFile(rutaObjetivo);
            var ext = Path.GetExtension(rutaNormalizada);

            if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                var reader = fileReader ?? throw new InvalidOperationException(
                    "No se configuró ICfdiFileReader para validar directorios o archivos ZIP.");

                reader.EnumerateZipXmlSources(
                    rutaNormalizada,
                    onXmlStream: (displayName, stream) =>
                    {
                        var parseResult = parser.Parse(stream, displayName);
                        resultados.Add(ConstruirResultadoDesdeParseo(parseResult, displayName));
                    },
                    onError: err => resultados.Add(ConstruirResultadoError(err)),
                    cancellationToken: cancellationToken);
            }
            else if (ext.Equals(".xml", StringComparison.OrdinalIgnoreCase))
            {
                resultados.Add(Ejecutar(rutaNormalizada));
            }
            else
            {
                throw new ArgumentException(
                    $"Formato no soportado '{ext}'. Proporcione un archivo .xml, un archivo .zip o un directorio autorizado.",
                    nameof(rutaObjetivo));
            }
        }

        sw.Stop();
        var coherentes = resultados.Count(static r => r.EsCoherente);
        return new ValidacionCoherenciaLoteResultado(
            RutaValidada: rutaNormalizada,
            TotalArchivosEvaluados: resultados.Count,
            TotalCoherentes: coherentes,
            TotalIncoherentes: resultados.Count - coherentes,
            TotalErrores: resultados.Sum(static r => r.TotalErrores),
            TotalAdvertencias: resultados.Sum(static r => r.TotalAdvertencias),
            TiempoProcesamientoMs: sw.ElapsedMilliseconds,
            Resultados: resultados);
    }

    private ValidacionCoherenciaResultado ConstruirResultadoDesdeParseo(
        CfdiParseResult parseResult,
        string sourceName)
    {
        if (!parseResult.EsExitoso || parseResult.Comprobante is null)
        {
            var err = parseResult.Error ?? new ArchivoCfdiError(
                sourceName,
                "ERROR_LECTURA_XML",
                "No se pudo parsear el archivo XML como CFDI.");
            return ConstruirResultadoError(err);
        }

        return EvaluarComprobante(parseResult.Comprobante);
    }

    private static ValidacionCoherenciaResultado ConstruirResultadoError(ArchivoCfdiError err) =>
        new(
            ArchivoValidado: err.Archivo,
            Uuid: null,
            Version: string.Empty,
            TipoComprobante: "?",
            RfcEmisor: string.Empty,
            RfcReceptor: string.Empty,
            RegimenFiscalReceptor: null,
            UsoCfdi: null,
            MetodoPago: null,
            FormaPago: null,
            SubTotal: 0m,
            Descuento: 0m,
            TotalImpuestosTrasladados: 0m,
            TotalImpuestosRetenidos: 0m,
            TotalDeclarado: 0m,
            TotalCalculado: 0m,
            DiferenciaAritmetica: 0m,
            EsCoherente: false,
            TotalErrores: 1,
            TotalAdvertencias: 0,
            Hallazgos:
            [
                new HallazgoCoherenciaFiscal(
                    Codigo: err.CodigoError,
                    Severidad: "ERROR",
                    Regla: "Anexo 20 - Estructura y Seguridad XML",
                    Detalle: err.Detalle)
            ]);

    public ValidacionCoherenciaResultado EvaluarComprobante(CfdiComprobante cfdi)
    {
        ArgumentNullException.ThrowIfNull(cfdi);

        var hallazgos = new List<HallazgoCoherenciaFiscal>();

        // 1. Versión CFDI 4.0 y Timbre Fiscal Digital
        if (!cfdi.EsVersion40)
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "VERSION_NO_40",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Versión CFDI 4.0",
                Detalle: $"El comprobante tiene versión '{cfdi.Version}'. Se requiere versión vigente '4.0'."));
        }

        if (!cfdi.TieneTimbreFiscal)
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "SIN_TIMBRE_FISCAL",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Complemento TimbreFiscalDigital",
                Detalle: "El comprobante carece de UUID en el nodo tfd:TimbreFiscalDigital."));
        }

        // 2. Catálogo c_RegimenFiscal y matriz c_UsoCFDI ↔ RegimenFiscalReceptor (CFDI40161)
        var regimenValido = RegimenesFiscalesCatalogo.TryGetRegimen(cfdi.Receptor.RegimenFiscalReceptor, out _);
        if (!regimenValido)
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "REGIMEN_RECEPTOR_INVALIDO",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Catálogo c_RegimenFiscal (CFDI40147)",
                Detalle: $"El RegimenFiscalReceptor '{cfdi.Receptor.RegimenFiscalReceptor ?? "(vacío)"}' no existe en el catálogo oficial vigente del SAT."));
        }

        var usoValido = RegimenesFiscalesCatalogo.TryGetUsoCfdi(cfdi.Receptor.UsoCfdi, out _);
        if (!usoValido)
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "USOCFDI_INVALIDO",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Catálogo c_UsoCFDI",
                Detalle: $"El UsoCFDI '{cfdi.Receptor.UsoCfdi ?? "(vacío)"}' no existe en el catálogo oficial vigente del SAT."));
        }

        if (regimenValido && usoValido &&
            !RegimenesFiscalesCatalogo.EsUsoCfdiPermitidoParaRegimen(cfdi.Receptor.UsoCfdi, cfdi.Receptor.RegimenFiscalReceptor))
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "USOCFDI_INCOMPATIBLE_REGIMEN",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Matriz UsoCFDI vs RegimenFiscalReceptor (CFDI40161)",
                Detalle: $"El UsoCFDI '{cfdi.Receptor.UsoCfdi}' no es compatible con el RegimenFiscalReceptor '{cfdi.Receptor.RegimenFiscalReceptor}'."));
        }

        if (regimenValido &&
            !RegimenesFiscalesCatalogo.EsTipoPersonaCompatibleConRfc(cfdi.Receptor.Rfc, cfdi.Receptor.RegimenFiscalReceptor))
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "RFC_REGIMEN_TIPO_PERSONA_INCOHERENTE",
                Severidad: "ADVERTENCIA",
                Regla: "Anexo 20 - Consistencia Tipo de Persona RFC vs RegimenFiscalReceptor",
                Detalle: $"La longitud del RFC receptor '{cfdi.Receptor.Rfc}' ({cfdi.Receptor.Rfc.Length} caracteres) no coincide con el tipo de persona permitido para el régimen '{cfdi.Receptor.RegimenFiscalReceptor}'."));
        }

        // 3. Reglas específicas por TipoDeComprobante y cuadre aritmético
        decimal totalCalculado;
        switch (cfdi.TipoDeComprobante)
        {
            case CfdiTipoComprobante.Ingreso:
            case CfdiTipoComprobante.Egreso:
                ValidarIngresoOEgreso(cfdi, hallazgos);
                totalCalculado = cfdi.SubTotal
                    - cfdi.Descuento
                    + cfdi.Impuestos.TotalImpuestosTrasladados
                    + cfdi.Impuestos.ImpuestosLocalesTrasladados
                    - cfdi.Impuestos.TotalImpuestosRetenidos
                    - cfdi.Impuestos.ImpuestosLocalesRetenidos;
                var tieneLocales = cfdi.Impuestos.ImpuestosLocalesTrasladados != 0m
                    || cfdi.Impuestos.ImpuestosLocalesRetenidos != 0m;
                var formulaDesc = tieneLocales
                    ? "SubTotal - Descuento + TotalImpuestosTrasladados + ImpuestosLocalesTrasladados - TotalImpuestosRetenidos - ImpuestosLocalesRetenidos"
                    : "SubTotal - Descuento + TotalImpuestosTrasladados - TotalImpuestosRetenidos";
                ValidarCuadreAritmetico(cfdi.Total, totalCalculado, formulaDesc, hallazgos);
                break;

            case CfdiTipoComprobante.Pago:
                ValidarComprobantePago(cfdi, hallazgos);
                totalCalculado = 0m;
                break;

            case CfdiTipoComprobante.Nomina:
                ValidarComprobanteNomina(cfdi, hallazgos);
                // En Nómina 1.2 el ISR retenido ya forma parte de Descuento; no restar TotalImpuestosRetenidos doblemente.
                totalCalculado = cfdi.SubTotal - cfdi.Descuento;
                ValidarCuadreAritmetico(cfdi.Total, totalCalculado, "SubTotal - Descuento (Nómina 1.2)", hallazgos);
                break;

            case CfdiTipoComprobante.Traslado:
                ValidarComprobanteTraslado(cfdi, hallazgos);
                totalCalculado = 0m;
                break;

            default:
                totalCalculado = cfdi.Total;
                hallazgos.Add(new HallazgoCoherenciaFiscal(
                    Codigo: "TIPO_COMPROBANTE_INVALIDO",
                    Severidad: "ERROR",
                    Regla: "Anexo 20 - c_TipoDeComprobante",
                    Detalle: "TipoDeComprobante desconocido."));
                break;
        }

        var diferencia = Math.Abs(cfdi.Total - totalCalculado);
        var totalErrores = hallazgos.Count(static h => string.Equals(h.Severidad, "ERROR", StringComparison.OrdinalIgnoreCase));
        var totalAdvertencias = hallazgos.Count(static h => string.Equals(h.Severidad, "ADVERTENCIA", StringComparison.OrdinalIgnoreCase));

        return new ValidacionCoherenciaResultado(
            ArchivoValidado: cfdi.ArchivoOrigen,
            Uuid: cfdi.Uuid,
            Version: cfdi.Version,
            TipoComprobante: cfdi.TipoDeComprobante.ToSatCode(),
            RfcEmisor: cfdi.Emisor.Rfc,
            RfcReceptor: cfdi.Receptor.Rfc,
            RegimenFiscalReceptor: cfdi.Receptor.RegimenFiscalReceptor,
            UsoCfdi: cfdi.Receptor.UsoCfdi,
            MetodoPago: cfdi.MetodoPago,
            FormaPago: cfdi.FormaPago,
            SubTotal: cfdi.SubTotal,
            Descuento: cfdi.Descuento,
            TotalImpuestosTrasladados: cfdi.Impuestos.TotalImpuestosTrasladados,
            TotalImpuestosRetenidos: cfdi.Impuestos.TotalImpuestosRetenidos,
            TotalDeclarado: cfdi.Total,
            TotalCalculado: totalCalculado,
            DiferenciaAritmetica: diferencia,
            EsCoherente: totalErrores == 0,
            TotalErrores: totalErrores,
            TotalAdvertencias: totalAdvertencias,
            Hallazgos: hallazgos,
            ImpuestosLocalesTrasladados: cfdi.Impuestos.ImpuestosLocalesTrasladados,
            ImpuestosLocalesRetenidos: cfdi.Impuestos.ImpuestosLocalesRetenidos);
    }

    private static void ValidarIngresoOEgreso(CfdiComprobante cfdi, List<HallazgoCoherenciaFiscal> hallazgos)
    {
        if (cfdi.SubTotal < 0m
            || cfdi.Descuento < 0m
            || cfdi.Total < 0m
            || cfdi.Impuestos.ImpuestosLocalesTrasladados < 0m
            || cfdi.Impuestos.ImpuestosLocalesRetenidos < 0m)
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "MONTO_NEGATIVO",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Importes no negativos",
                Detalle: $"No se permiten montos negativos en SubTotal ({cfdi.SubTotal}), Descuento ({cfdi.Descuento}), Total ({cfdi.Total}), ImpuestosLocalesTrasladados ({cfdi.Impuestos.ImpuestosLocalesTrasladados}) o ImpuestosLocalesRetenidos ({cfdi.Impuestos.ImpuestosLocalesRetenidos})."));
        }

        if (cfdi.Descuento > cfdi.SubTotal)
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "DESCUENTO_MAYOR_SUBTOTAL",
                Severidad: "ERROR",
                Regla: "Anexo 20 - CFDI40110 (Descuento <= SubTotal)",
                Detalle: $"El Descuento ({cfdi.Descuento:0.00}) no puede ser mayor que el SubTotal ({cfdi.SubTotal:0.00})."));
        }

        if (string.Equals(cfdi.MetodoPago, "PUE", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(cfdi.FormaPago) || string.Equals(cfdi.FormaPago, "99", StringComparison.Ordinal))
            {
                hallazgos.Add(new HallazgoCoherenciaFiscal(
                    Codigo: "PUE_CON_FORMA_PAGO_99",
                    Severidad: "ERROR",
                    Regla: "Anexo 20 - Guía de Llenado PUE vs FormaPago",
                    Detalle: $"Un CFDI con MetodoPago='PUE' requiere una FormaPago específica distinta de '99' (Por definir). Valor encontrado: '{cfdi.FormaPago ?? "(vacío)"}'."));
            }
        }
        else if (string.Equals(cfdi.MetodoPago, "PPD", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.Equals(cfdi.FormaPago, "99", StringComparison.Ordinal))
            {
                hallazgos.Add(new HallazgoCoherenciaFiscal(
                    Codigo: "PPD_CON_FORMA_PAGO_DISTINTA_99",
                    Severidad: "ERROR",
                    Regla: "Anexo 20 - Guía de Llenado PPD vs FormaPago",
                    Detalle: $"Un CFDI con MetodoPago='PPD' debe registrar estrictamente FormaPago='99' (Por definir). Valor encontrado: '{cfdi.FormaPago ?? "(vacío)"}'."));
            }
        }
        else
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "METODO_PAGO_INVALIDO",
                Severidad: "ERROR",
                Regla: "Anexo 20 - c_MetodoPago",
                Detalle: $"Para comprobantes tipo '{cfdi.TipoDeComprobante.ToSatCode()}' se requiere MetodoPago 'PUE' o 'PPD'. Valor encontrado: '{cfdi.MetodoPago ?? "(vacío)"}'."));
        }
    }

    private static void ValidarComprobantePago(CfdiComprobante cfdi, List<HallazgoCoherenciaFiscal> hallazgos)
    {
        if (cfdi.SubTotal != 0m || cfdi.Total != 0m || cfdi.Descuento != 0m)
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "CFDI_PAGO_INCOHERENTE",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Complemento para Recepción de Pagos 2.0",
                Detalle: $"Un CFDI tipo 'P' debe tener SubTotal=0, Descuento=0 y Total=0. Valores encontrados: SubTotal={cfdi.SubTotal}, Descuento={cfdi.Descuento}, Total={cfdi.Total}."));
        }

        if (!string.Equals(cfdi.Moneda, "XXX", StringComparison.OrdinalIgnoreCase))
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "CFDI_PAGO_INCOHERENTE",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Complemento para Recepción de Pagos 2.0",
                Detalle: $"Un CFDI tipo 'P' debe registrar Moneda='XXX'. Valor encontrado: '{cfdi.Moneda}'."));
        }

        if (!string.Equals(cfdi.Receptor.UsoCfdi, "CP01", StringComparison.OrdinalIgnoreCase))
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "CFDI_PAGO_INCOHERENTE",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Complemento para Recepción de Pagos 2.0",
                Detalle: $"Un CFDI tipo 'P' debe registrar UsoCFDI='CP01'. Valor encontrado: '{cfdi.Receptor.UsoCfdi ?? "(vacío)"}'."));
        }

        if (!string.IsNullOrWhiteSpace(cfdi.MetodoPago) || !string.IsNullOrWhiteSpace(cfdi.FormaPago))
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "CFDI_PAGO_INCOHERENTE",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Complemento para Recepción de Pagos 2.0",
                Detalle: $"Un CFDI tipo 'P' no debe incluir MetodoPago ni FormaPago en el encabezado (encontrado: MetodoPago='{cfdi.MetodoPago}', FormaPago='{cfdi.FormaPago}')."));
        }

        if (cfdi.Pagos.Count == 0)
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "CFDI_PAGO_INCOHERENTE",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Complemento para Recepción de Pagos 2.0",
                Detalle: "Un CFDI tipo 'P' debe incluir al menos un nodo pago20:Pago en su complemento."));
        }
        else
        {
            foreach (var pago in cfdi.Pagos)
            {
                if (pago.Monto <= 0m)
                {
                    hallazgos.Add(new HallazgoCoherenciaFiscal(
                        Codigo: "CFDI_PAGO_INCOHERENTE",
                        Severidad: "ERROR",
                        Regla: "Anexo 20 - Pagos 2.0 (CRP20201)",
                        Detalle: $"El monto del nodo pago20:Pago debe ser mayor a cero. Valor encontrado: {pago.Monto:0.00}."));
                }

                foreach (var dr in pago.DoctosRelacionados)
                {
                    var saldoEsperado = dr.ImpSaldoAnt - dr.ImpPagado;
                    if (Math.Abs(saldoEsperado - dr.ImpSaldoInsoluto) > ToleranciaRedondeoSat)
                    {
                        hallazgos.Add(new HallazgoCoherenciaFiscal(
                            Codigo: "DESCUADRE_SALDO_INSOLUTO_REP",
                            Severidad: "ERROR",
                            Regla: "Anexo 20 - Pagos 2.0 (ImpSaldoAnt - ImpPagado == ImpSaldoInsoluto)",
                            Detalle: $"En DoctoRelacionado '{dr.IdDocumento}': ImpSaldoAnt ({dr.ImpSaldoAnt:0.00}) - ImpPagado ({dr.ImpPagado:0.00}) = {saldoEsperado:0.00}, pero ImpSaldoInsoluto declarado es {dr.ImpSaldoInsoluto:0.00}."));
                    }

                    if (dr.ImpPagado <= 0m || dr.ImpSaldoInsoluto < 0m)
                    {
                        hallazgos.Add(new HallazgoCoherenciaFiscal(
                            Codigo: "CFDI_PAGO_INCOHERENTE",
                            Severidad: "ERROR",
                            Regla: "Anexo 20 - Pagos 2.0 (Montos DoctoRelacionado)",
                            Detalle: $"En DoctoRelacionado '{dr.IdDocumento}': ImpPagado debe ser > 0 ({dr.ImpPagado:0.00}) e ImpSaldoInsoluto >= 0 ({dr.ImpSaldoInsoluto:0.00})."));
                    }
                }
            }
        }
    }

    private static void ValidarComprobanteNomina(CfdiComprobante cfdi, List<HallazgoCoherenciaFiscal> hallazgos)
    {
        if (!string.Equals(cfdi.Receptor.UsoCfdi, "CN01", StringComparison.OrdinalIgnoreCase))
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "CFDI_NOMINA_INCOHERENTE",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Complemento de Nómina 1.2",
                Detalle: $"Un CFDI tipo 'N' debe registrar UsoCFDI='CN01'. Valor encontrado: '{cfdi.Receptor.UsoCfdi ?? "(vacío)"}'."));
        }

        if (!string.Equals(cfdi.Receptor.RegimenFiscalReceptor, "605", StringComparison.Ordinal))
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "CFDI_NOMINA_INCOHERENTE",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Complemento de Nómina 1.2",
                Detalle: $"Un CFDI tipo 'N' debe registrar RegimenFiscalReceptor='605' (Sueldos y Salarios). Valor encontrado: '{cfdi.Receptor.RegimenFiscalReceptor ?? "(vacío)"}'."));
        }

        if (!string.Equals(cfdi.MetodoPago, "PUE", StringComparison.OrdinalIgnoreCase))
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "CFDI_NOMINA_INCOHERENTE",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Complemento de Nómina 1.2",
                Detalle: $"Un CFDI tipo 'N' debe registrar MetodoPago='PUE'. Valor encontrado: '{cfdi.MetodoPago ?? "(vacío)"}'."));
        }

        if (!string.IsNullOrWhiteSpace(cfdi.FormaPago))
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "CFDI_NOMINA_INCOHERENTE",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Complemento de Nómina 1.2",
                Detalle: $"Un CFDI tipo 'N' no debe incluir el atributo FormaPago. Valor encontrado: '{cfdi.FormaPago}'."));
        }
    }

    private static void ValidarComprobanteTraslado(CfdiComprobante cfdi, List<HallazgoCoherenciaFiscal> hallazgos)
    {
        if (cfdi.SubTotal != 0m || cfdi.Total != 0m || cfdi.Descuento != 0m)
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "CFDI_TRASLADO_INCOHERENTE",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Comprobante de Traslado",
                Detalle: $"Un CFDI tipo 'T' debe tener SubTotal=0, Descuento=0 y Total=0. Valores encontrados: SubTotal={cfdi.SubTotal}, Descuento={cfdi.Descuento}, Total={cfdi.Total}."));
        }

        if (!string.Equals(cfdi.Moneda, "XXX", StringComparison.OrdinalIgnoreCase))
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "CFDI_TRASLADO_INCOHERENTE",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Comprobante de Traslado",
                Detalle: $"Un CFDI tipo 'T' debe registrar Moneda='XXX'. Valor encontrado: '{cfdi.Moneda}'."));
        }

        if (!string.IsNullOrWhiteSpace(cfdi.MetodoPago) || !string.IsNullOrWhiteSpace(cfdi.FormaPago))
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "CFDI_TRASLADO_INCOHERENTE",
                Severidad: "ERROR",
                Regla: "Anexo 20 - Comprobante de Traslado",
                Detalle: $"Un CFDI tipo 'T' no debe incluir MetodoPago ni FormaPago (encontrado: MetodoPago='{cfdi.MetodoPago}', FormaPago='{cfdi.FormaPago}')."));
        }
    }

    private static void ValidarCuadreAritmetico(
        decimal totalDeclarado,
        decimal totalCalculado,
        string formulaDescripcion,
        List<HallazgoCoherenciaFiscal> hallazgos)
    {
        var diferencia = Math.Abs(totalDeclarado - totalCalculado);
        if (diferencia > ToleranciaRedondeoSat)
        {
            hallazgos.Add(new HallazgoCoherenciaFiscal(
                Codigo: "DESCUADRE_ARITMETICO_TOTAL",
                Severidad: "ERROR",
                Regla: $"Anexo 20 - Cuadre Aritmético ({formulaDescripcion}, tolerancia <= {ToleranciaRedondeoSat:0.00})",
                Detalle: $"Total declarado ({totalDeclarado:0.00}) difiere del total calculado ({totalCalculado:0.00}) por {diferencia:0.00}."));
        }
    }
}
