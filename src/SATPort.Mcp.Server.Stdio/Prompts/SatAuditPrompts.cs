using System.ComponentModel;
using ModelContextProtocol.Server;

namespace SATPort.Mcp.Server.Stdio.Prompts;

[McpServerPromptType]
public sealed class SatAuditPrompts
{
    [McpServerPrompt(
        Name = "cierre-mensual-iva",
        Title = "Cierre Mensual de IVA (Flujo de Efectivo SAT CFDI 4.0)")]
    [Description(
        "Plantilla estructurada de auditoría fiscal para cierre mensual de IVA en México bajo base de flujo de efectivo " +
        "(Art. 1-B, 5 y 11 LIVA). Orquesta secuencialmente auditar_carpeta_cfdi, conciliar_ppd_complementos, " +
        "validar_coherencia_fiscal y verificar_estatus_sat para emitir un dictamen ejecutivo de IVA trasladado vs. " +
        "IVA acreditable con alertas de riesgo fiscal.")]
    public static string CierreMensualIva(
        [Description("Ruta absoluta del directorio autorizado que contiene los XML/ZIP del mes a auditar.")]
        string rutaDirectorio,
        [Description("RFC del contribuyente bajo auditoría (12 o 13 caracteres).")]
        string rfcContribuyente,
        [Description("Periodo fiscal a dictaminar en formato AAAA-MM (ej. 2026-11).")]
        string periodo = "actual")
    {
        var rfc = string.IsNullOrWhiteSpace(rfcContribuyente)
            ? "(RFC_NO_ESPECIFICADO)"
            : rfcContribuyente.Trim().ToUpperInvariant();

        return $"""
            Eres un Auditor Fiscal Senior especializado en IVA y CFDI 4.0 (Anexo 20 SAT, México).
            Ejecuta el pre-cierre mensual de IVA para el contribuyente **{rfc}** correspondiente al periodo **{periodo}** usando estrictamente las herramientas deterministas de `SATPort.Mcp` sobre el directorio `{rutaDirectorio}`.
            NO realices sumas mentales ni estimes importes fuera de los valores exactos devueltos por las herramientas.

            ### Paso 1 — Auditoría Integral de Comprobantes
            1. Invoca `auditar_carpeta_cfdi(rutaDirectorio: "{rutaDirectorio}", incluirSubcarpetas: true, rfcContribuyente: "{rfc}")`.
            2. Clasifica los comprobantes por rol (`Emisor` vs `Receptor`), tipo (`I`, `E`, `P`, `N`, `T`) y método de pago (`PUE` vs `PPD`).
            3. Registra todos los errores estructurales (`VERSION_NO_40`, `UUID_DUPLICADO`, `XML_CORRUPTO`, `XXE_DTD_PROHIBIDO`).

            ### Paso 2 — Conciliación Determinista PPD vs REP 2.0
            1. Invoca `conciliar_ppd_complementos(rutaDirectorio: "{rutaDirectorio}", rfcReceptor: "{rfc}")`.
            2. Identifica todas las facturas recibidas PPD en estado `SIN_REP` (alto riesgo: IVA NO acreditable todavía), `PARCIAL` (verificar saldo insoluto), `LIQUIDADA` y `SOBREPAGO`, así como alertas de descuadre de saldo insoluto o complementos huérfanos.

            ### Paso 3 — Validación de Coherencia Fiscal (Anexo 20)
            1. Para cualquier CFDI con alertas, montos relevantes o dudas de deducibilidad, invoca `validar_coherencia_fiscal(rutaArchivoXml)` verificando compatibilidad `UsoCFDI ↔ RegimenFiscalReceptor` (`CFDI40161`), regla `PUE` (`FormaPago != 99`), `PPD` (`FormaPago == 99`) y cuadre aritmético (`<= 0.01`).
            2. Si necesitas verificar reglas de catálogo, consulta los recursos `sat://catalogos/regimenes-fiscales` y `sat://catalogos/motivos-cancelacion`.

            ### Paso 4 — Verificación de Estatus Vigente y EFOS ante el SAT
            1. Invoca `verificar_estatus_sat(uuid, rfcEmisor, rfcReceptor, total)` priorizando: (a) facturas recibidas de mayor monto, (b) facturas PPD liquidadas/parciales y sus REPs, y (c) facturas emitidas relevantes.
            2. Marca como **ALERTA CRÍTICA** cualquier comprobante con `Estado = "Cancelado"` o `ValidacionEFOS` distinto de `"200"`/`"201"` (riesgo Art. 69-B CFF).

            ### Paso 5 — Dictamen Ejecutivo de Pre-Cierre de IVA (Base Flujo de Efectivo — LIVA Art. 1-B, 5 y 11)
            Entrega una tabla numérica exacta y concisa separando:
            1. **IVA Trasladado Efectivamente Cobrado:**
               - (+) IVA de CFDIs emitidos tipo `I` con `MetodoPago="PUE"` vigentes.
               - (-) IVA de notas de crédito emitidas tipo `E` con `MetodoPago="PUE"` vigentes.
               - (+) IVA efectivamente cobrado en complementos `P` (REP 2.0) emitidos en el periodo.
               - *(Informativo fuera de base)*: IVA de emitidas `I` con `PPD` aún sin cobrar.
            2. **IVA Acreditable Efectivamente Pagado:**
               - (+) IVA de CFDIs recibidos tipo `I` con `MetodoPago="PUE"` vigentes y coherentes.
               - (-) IVA de notas de crédito recibidas tipo `E` con `MetodoPago="PUE"` vigentes.
               - (+) IVA proporcional efectivamente pagado en complementos `P` (REP 2.0) recibidos vigentes.
               - *(Excluido / Pendiente)*: IVA de recibidas `I` con `PPD` sin complemento (`SIN_REP`) — señalar riesgo fiscal explícito.
            3. **IVA Retenido (sección separada, NO mezclar con Nómina):**
               - IVA retenido por clientes (disminuye IVA a cargo del contribuyente).
               - IVA retenido a proveedores (entero propio por separado en declaración de retenciones).
               - Segregar ISR de Nómina (`N`) como informativo aparte.
            4. **Saldo Preliminar de IVA del Periodo:** `IVA Trasladado Cobrado - IVA Acreditable Pagado - IVA Retenido por Clientes` (indicando si resulta **IVA a Cargo** o **IVA a Favor**).
            5. **Matriz de Riesgos Fiscales y Acciones Correctivas:** listar CFDIs cancelados, PPD sin REP, alertas EFOS 69-B, errores `PUE+99` / `CFDI40161` y UUIDs duplicados.

            > **Nota obligatoria de alcance:** Incluye al final un descargo indicando que este dictamen constituye un **pre-cierre técnico determinista basado exclusivamente en los XML proporcionados**, y debe ser validado con conciliación bancaria, estados de cuenta y revisión final de un Contador Público Certificado antes de presentar la declaración mensual ante el SAT.
            """;
    }
}
