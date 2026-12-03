using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using SATPort.Mcp.Application.UseCases;

namespace SATPort.Mcp.Server.Stdio.Tools;

[McpServerToolType]
public sealed class SatComplianceTools(
    ConciliarPpdComplementosUseCase conciliarPpdUseCase,
    ValidarCoherenciaFiscalUseCase validarCoherenciaUseCase,
    VerificarEstatusSatUseCase verificarEstatusSatUseCase,
    ILogger<SatComplianceTools> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    [McpServerTool(
        Name = "conciliar_ppd_complementos",
        Title = "Conciliar Facturas PPD vs Complementos de Pago (REP 2.0)",
        ReadOnly = true,
        Idempotent = true,
        Destructive = false,
        OpenWorld = false)]
    [Description(
        "Identifica todas las facturas CFDI 4.0 tipo Ingreso (I) recibidas con MetodoPago='PPD' dirigidas a rfcReceptor " +
        "dentro de un directorio autorizado y las cruza determinísticamente por UUID (IdDocumento) contra los nodos " +
        "pago20:DoctoRelacionado de los CFDI tipo Pago (P). Detecta facturas sin complemento (SIN_REP), pagos parciales, " +
        "facturas liquidadas, sobrepagos, descuadres de saldo insoluto, secuencia inconsistente de parcialidades, " +
        "operaciones multimoneda y complementos huérfanos.")]
    public string ConciliarPpdComplementos(
        [Description("Ruta absoluta del directorio autorizado que contiene archivos .xml o .zip de CFDIs y REPs.")]
        string rutaDirectorio,
        [Description("RFC del contribuyente receptor cuyas facturas PPD recibidas serán conciliadas.")]
        string rfcReceptor,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "Iniciando conciliación PPD vs REP 2.0 en '{Directorio}' para receptor {RfcReceptor}",
            rutaDirectorio,
            rfcReceptor);

        var resultado = conciliarPpdUseCase.Ejecutar(
            rutaDirectorio: rutaDirectorio,
            rfcReceptor: rfcReceptor,
            cancellationToken: cancellationToken);

        logger.LogInformation(
            "Conciliación PPD completada en {ElapsedMs} ms: {Total} PPD ({SinRep} sin REP, {Parciales} parciales, {Liquidadas} liquidadas, {Sobrepago} sobrepago, {Alertas} alertas).",
            resultado.TiempoProcesamientoMs,
            resultado.TotalFacturasPpd,
            resultado.TotalSinComplemento,
            resultado.TotalPagosParciales,
            resultado.TotalLiquidadas,
            resultado.TotalConSobrepago,
            resultado.Alertas.Count);

        return JsonSerializer.Serialize(resultado, JsonOptions);
    }

    [McpServerTool(
        Name = "validar_coherencia_fiscal",
        Title = "Validar Coherencia Fiscal CFDI 4.0 (Anexo 20)",
        ReadOnly = true,
        Idempotent = true,
        Destructive = false,
        OpenWorld = false)]
    [Description(
        "Audita determinísticamente un archivo XML CFDI 4.0 autorizado aplicando las reglas de negocio del Anexo 20 del SAT: " +
        "versión 4.0 y timbre fiscal, matriz oficial UsoCFDI ↔ RegimenFiscalReceptor (CFDI40161), congruencia de tipo de persona " +
        "del RFC, regla PUE con FormaPago distinta de 99, PPD con FormaPago estrictamente 99, invariantes de CFDI tipo P/N/T " +
        "y cuadre aritmético exacto en decimal (tolerancia SAT 0.01).")]
    public string ValidarCoherenciaFiscal(
        [Description("Ruta absoluta del archivo .xml CFDI dentro de un directorio autorizado.")]
        string rutaArchivoXml)
    {
        logger.LogInformation("Validando coherencia fiscal Anexo 20 de '{Archivo}'", rutaArchivoXml);

        var resultado = validarCoherenciaUseCase.Ejecutar(rutaArchivoXml);

        logger.LogInformation(
            "Validación fiscal completada para '{Archivo}': EsCoherente={Coherente}, Errores={Errores}, Advertencias={Advertencias}.",
            resultado.ArchivoValidado,
            resultado.EsCoherente,
            resultado.TotalErrores,
            resultado.TotalAdvertencias);

        return JsonSerializer.Serialize(resultado, JsonOptions);
    }

    [McpServerTool(
        Name = "verificar_estatus_sat",
        Title = "Verificar Estatus de CFDI en Web Service SOAP del SAT",
        ReadOnly = true,
        Idempotent = true,
        Destructive = false,
        OpenWorld = true)]
    [Description(
        "Construye la expresión impresa estándar del SAT (?re=...&rr=...&tt=...&id=...) y consulta de forma síncrona " +
        "y resiliente (Polly con reintentos exponenciales y Circuit Breaker) el Web Service SOAP oficial del SAT " +
        "(ConsultaCFDIService.svc). Retorna CodigoEstatus, Estado (Vigente/Cancelado/No Encontrado), EsCancelable, " +
        "EstatusCancelacion y ValidacionEFOS (Art. 69-B CFF).")]
    public async Task<string> VerificarEstatusSatAsync(
        [Description("UUID (Folio Fiscal de 36 caracteres) del CFDI a consultar ante el SAT.")]
        string uuid,
        [Description("RFC del emisor del CFDI (12 o 13 caracteres).")]
        string rfcEmisor,
        [Description("RFC del receptor del CFDI (12 o 13 caracteres).")]
        string rfcReceptor,
        [Description("Monto total exacto del CFDI en formato decimal (0 para complementos de pago tipo P).")]
        decimal total,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "Iniciando verificación de estatus SAT para UUID {Uuid} (Emisor={Emisor}, Receptor={Receptor}, Total={Total})",
            uuid,
            rfcEmisor,
            rfcReceptor,
            total);

        var resultado = await verificarEstatusSatUseCase
            .EjecutarAsync(uuid, rfcEmisor, rfcReceptor, total, cancellationToken)
            .ConfigureAwait(false);

        logger.LogInformation(
            "Consulta SAT completada para UUID {Uuid}: ConsultaExitosa={Exitosa}, Estado={Estado}, EFOS={Efos}.",
            resultado.Uuid,
            resultado.ConsultaExitosa,
            resultado.Estado,
            resultado.ValidacionEfos ?? "(n/a)");

        return JsonSerializer.Serialize(resultado, JsonOptions);
    }
}
