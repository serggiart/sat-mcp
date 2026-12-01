# Manual Técnico — SATPort.Mcp (`sat-mcp`)

> **Servidor Model Context Protocol (MCP) determinista de Auditoría Fiscal CFDI 4.0 (Anexo 20) y Conciliación SAT para México.**
> Stack: `.NET 11.0` / `C# 15` | SDK Oficial: `ModelContextProtocol v2.4.0` | Arquitectura Limpia (Clean Architecture)

---

## 1. ¿Qué es SATPort.Mcp y qué problema resuelve?

En México, el SAT fiscaliza de forma automatizada los comprobantes fiscales digitales (**CFDI 4.0**). Cualquier diferencia entre los XML emitidos/recibidos, los Complementos de Pago (**REP 2.0**) y las declaraciones mensuales puede derivar en cartas invitación, rechazo de deducciones o restricción temporal de los Certificados de Sello Digital (**CSD**).

El problema de pedirle directamente a un LLM (ChatGPT, Claude, Gemini) que "revise tus facturas" es doble:
1. **Alucinaciones aritméticas:** los modelos de lenguaje no son motores contables deterministas y cometen errores al sumar miles de centavos o cruzar decenas de UUIDs.
2. **Privacidad fiscal (LFPDPPP):** subir XMLs reales con RFCs, nóminas y montos a servicios de terceros expone datos confidenciales.

**SATPort.Mcp** resuelve ambos problemas actuando como un **puente determinista local**: el agente IA razona en lenguaje natural y decide qué auditar, pero **todo el parseo XML, la aritmética en `decimal` exacto y el cruce de reglas fiscales ocurren en código C# compilado dentro de tu máquina**, devolviendo al agente un JSON estructurado y auditable.

---

## 2. Cómo Funciona el MCP (Flujo de Ejecución)

```text
Usuario (Lenguaje Natural: "Audita los CFDIs de noviembre y valida IVA")
        │
        ▼
Cliente MCP (Antigravity / Claude Desktop / GitHub Copilot)
        │  JSON-RPC 2.0 vía stdin/stdout (Community) o Streamable HTTP (Pro)
        ▼
SATPort.Mcp.Server.Stdio  ──(logs estrictos a stderr)──▶ Diagnóstico local
        │
        ▼
SATPort.Mcp.Application   (Parser CFDI 4.0 anti-XXE + Casos de Uso)
        │
        ├──▶ SATPort.Mcp.Domain         (Entidades inmutables, solo decimal, Catálogos SAT)
        └──▶ SATPort.Mcp.Infrastructure (Guardia AllowedDirectories, Lector XML/ZIP, SOAP SAT)
```

### Reglas de Ingeniería No Negociables
- **Precisión financiera absoluta:** todos los importes (`SubTotal`, `Descuento`, `Total`, `IVA`, `ISR`, `IEPS`, saldos insolutos) usan exclusivamente `decimal`. Está prohibido usar `double` o `float`.
- **Transporte `stdio` limpio:** `stdout` se reserva al 100% para tramas JSON-RPC 2.0. Todo `ILogger` se redirige a `stderr` mediante `LogToStandardErrorThreshold = LogLevel.Trace`.
- **Compilación estricta:** `<Nullable>enable</Nullable>` y `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` en toda la solución.

---

## 3. Arquitectura de la Solución (`SATPort.Mcp.slnx`)

| Proyecto | Responsabilidad | Dependencias |
| :--- | :--- | :--- |
| `src/SATPort.Mcp.Domain` | Modelos inmutables (`CfdiComprobante`, `CfdiImpuestosResumen`, `CfdiPagoResumen`, `AuditoriaCarpetaResultado`) y catálogos SAT. | **Ninguna** |
| `src/SATPort.Mcp.Application` | Parser seguro de Anexo 20 (`Cfdi40XmlParser`), casos de uso (`AuditarCarpetaCfdiUseCase`) e interfaces desacopladas. | `Domain` |
| `src/SATPort.Mcp.Infrastructure` | Guardia anti-Path Traversal (`AllowedDirectoryGuard`), lector streaming de `.xml` y `.zip` (`FileSystemCfdiReader`) y futuro cliente SOAP SAT con Polly. | `Application` |
| `src/SATPort.Mcp.Server.Stdio` | Host consola MCP (`ModelContextProtocol v2.4.0` + `Microsoft.Extensions.Hosting`) con transporte `stdio`. | `Application`, `Infrastructure` |
| `tests/SATPort.Mcp.UnitTests` | Suite `xUnit`: precisión decimal, tipos CFDI, bloqueo XXE, Path Traversal, archivos `.zip` y benchmark de 1,000 XMLs `< 1.5s`. | Todos los anteriores |
| `samples/cfdi-40-fixtures` | XMLs CFDI 4.0 anonimizados (Ingreso PUE, Ingreso PPD con retenciones, Egreso, Pago REP 2.0, Nómina 1.2). | — |

---

## 4. Capacidades y Primitivas MCP (Estado Actual vs Roadmap)

### 4.1 Disponible Hoy — Sprint 1 (Completado y Verificado)
- **Tool `auditar_carpeta_cfdi`** (`ReadOnly=true`, `Idempotent=true`, `Destructive=false`, `OpenWorld=false`):
  - **Parámetros:** `rutaDirectorio` (`string`), `incluirSubcarpetas` (`bool`, default `true`), `rfcContribuyente` (`string?`, opcional).
  - **Qué hace:**
    1. Valida que `rutaDirectorio` esté dentro de `AllowedDirectories` (bloqueando cualquier Path Traversal o symlink fuera de ámbito).
    2. Escanea de forma recursiva u opcional archivos `.xml` y contenedores `.zip` en modo *streaming*.
    3. Clasifica comprobantes por tipo oficial SAT: `I` (Ingreso), `E` (Egreso), `P` (Pago REP 2.0), `N` (Nómina 1.2), `T` (Traslado).
    4. Valida versión `4.0`, extrae `UUID` de `tfd:TimbreFiscalDigital`, detecta `UUID_DUPLICADO`, extrae `SubTotal`, `Descuento`, `Total`, `IVA Trasladado`, `IVA Retenido` e `ISR Retenido` (incluyendo deducciones de Nómina 1.2 y totales de Pagos 2.0).
    5. Filtra opcionalmente por `rfcContribuyente` identificando si actuó como `Emisor`, `Receptor` o `Emisor/Receptor`.
    6. Reporta errores estructurados (`XXE_DTD_PROHIBIDO`, `XML_CORRUPTO`, `NO_ES_CFDI`, `VERSION_NO_40`, `SIN_TIMBRE_FISCAL`, `ZIP_CORRUPTO`) sin abortar el lote.
  - **Rendimiento verificado:** `1,000` XMLs CFDI 4.0 procesados en **~220 ms** (meta del Plan Maestro: `< 1,500 ms`).

### 4.2 Roadmap — Sprints 2 a 4
- **Sprint 2 (Motor de Conciliación y Estatus SAT):**
  - `conciliar_ppd_complementos`: cruza facturas `PPD` contra nodos `pago20:DoctoRelacionado` (ya parseados desde Sprint 1) para detectar facturas sin REP, pagos parciales y saldos insolutos.
  - `verificar_estatus_sat`: consulta SOAP síncrona al Web Service oficial `ConsultaCFDIService.svc` con reintentos exponenciales y *Circuit Breaker* (Polly), devolviendo `Vigente`/`Cancelado`, `EsCancelable`, `EstatusCancelacion` y `ValidacionEFOS`.
  - `validar_coherencia_fiscal`: valida matriz `UsoCFDI` vs `RegimenFiscalReceptor`, regla `PUE` vs `FormaPago != 99` y cuadre aritmético de impuestos.
  - **Resources:** `sat://catalogos/regimenes-fiscales` y `sat://catalogos/motivos-cancelacion`.
  - **Prompt:** `cierre-mensual-iva` (orquesta auditoría + conciliación PPD + estatus SAT para dictamen ejecutivo de IVA acreditable vs trasladado).
- **Sprint 3 (Empaquetado Open Source Community):**
  - Empaquetado como `dotnet tool install -g SATPort.Mcp`, documentación pública y diagramas de secuencia.
- **Sprint 4 (Edición Pro / SaaS B2B):**
  - `SATPort.Mcp.Server.Http` (`Streamable HTTP` sobre ASP.NET Core), OAuth 2.1 / API Key, Descarga Masiva SAT con `e.firma` (`.cer`/`.key`), listas Art. 69/69-B (EFOS) y operación multi-RFC en Docker.

---

## 5. Seguridad, Cumplimiento LFPDPPP y Guardrails

1. **Zero-Trust Local (Edición Community):** ningún XML, RFC ni monto sale hacia servidores de terceros. El procesamiento ocurre 100% en memoria local.
2. **Prevención de Path Traversal y Symlinks (`AllowedDirectoryGuard`):** toda ruta se normaliza con `Path.GetFullPath()`, valida límites exactos de separador de directorio (impidiendo ataques por prefijo hermano como `/permitido-malicioso`) y resuelve enlaces simbólicos. Si `AllowedDirectories` está vacío, **se deniega todo acceso por defecto**.
3. **Protección Anti-XXE (`Cfdi40XmlParser`):** todos los `XmlReader` se crean con `DtdProcessing.Prohibit`, `XmlResolver = null` y `MaxCharactersFromEntities = 0`. Cualquier intento DTD/XXE se rechaza con código `XXE_DTD_PROHIBIDO`.
4. **Protección contra Zip Bombs y archivos gigantes:** límites configurables (`MaxXmlBytes = 10 MB`, `MaxZipEntriesPerArchive = 10,000`) y descarte de metadatos `__MACOSX/`.

---

## 6. Alcance Real y Limitaciones Conocidas

Para usar **SATPort.Mcp** con rigor profesional, es fundamental tener claras sus fronteras:

| Dimensión | Qué SÍ hace | Qué NO hace (Limitación explícita) |
| :--- | :--- | :--- |
| **Naturaleza Fiscal** | Auditoría técnica determinista, clasificación, sumas exactas, detección de discrepancias y cruces de XMLs CFDI 4.0. | **No sustituye a un Contador Público Certificado ni emite dictámenes fiscales con validez legal ante el SAT.** |
| **Operaciones con el SAT (Community)** | Lee archivos locales `.xml`/`.zip` y (en Sprint 2) consulta el estatus público vía SOAP. | **No timbra, no cancela CFDIs, no presenta declaraciones mensuales ni almacena `e.firma`/CSD** (Descarga Masiva con `e.firma` corresponde a Sprint 4 / Pro). |
| **Versiones CFDI** | Valida y audita **CFDI 4.0 (Anexo 20)**, Pagos 2.0 y Nómina 1.2. | Comprobantes legados **CFDI 3.3** se reportan como alerta `VERSION_NO_40`; no incluye aún complementos especializados como Carta Porte 3.1 o Comercio Exterior. |
| **Estatus de Cancelación (Sprint 1)** | Audita la integridad estructural y matemática de los XML locales. | Mientras no se ejecute `verificar_estatus_sat` (Sprint 2), un XML en disco puede estar **cancelado ante el SAT** sin reflejarlo en el archivo local. |
| **Disponibilidad SAT** | 100% offline para auditoría local y conciliación PPD. | Las consultas en línea al SAT (Sprint 2+) dependen de la disponibilidad del portal SOAP del SAT, que presenta ventanas frecuentes de intermitencia. |
| **Tamaño de Lotes** | Optimizado para miles de XMLs (~220 ms por cada 1,000 XMLs) con límite de 10 MB por XML y 10,000 XMLs por ZIP. | No está diseñado para procesar archivos XML individuales mayores a 10 MB sin ajustar `MaxXmlBytes` ni reemplaza una base de datos histórica ERP para millones de CFDIs. |

---

## 7. Compilación, Pruebas y Registro en Antigravity

### Compilar y ejecutar pruebas
```bash
dotnet build SATPort.Mcp.slnx -c Release
dotnet test SATPort.Mcp.slnx -c Release --no-build
```

### Configuración en `~/.gemini/antigravity/mcp_config.json`
Autoriza únicamente las carpetas con tus CFDIs mediante `SATPORT_ALLOWED_DIRECTORIES` (separadas por `:` en macOS/Linux o `;` en Windows):

```json
{
  "mcpServers": {
    "satport-mcp": {
      "command": "/usr/local/share/dotnet/dotnet",
      "args": [
        "/RUTA/A/sat-mcp/src/SATPort.Mcp.Server.Stdio/bin/Release/net11.0/SATPort.Mcp.Server.Stdio.dll"
      ],
      "env": {
        "SATPORT_ALLOWED_DIRECTORIES": "/RUTA/A/TUS/CFDIS"
      }
    }
  }
}
```
