# Manual Técnico — SATPort.Mcp (`sat-mcp`)

> **Servidor Model Context Protocol (MCP) determinista de Auditoría Fiscal CFDI 4.0 (Anexo 20) y Conciliación SAT para México.**
> Stack: `.NET 11.0` / `C# 15` | SDK Oficial: `ModelContextProtocol v2.4.0` | Resiliencia: `Microsoft.Extensions.Http.Resilience v11.0.1` (Polly) | Clean Architecture

---

## 1. ¿Qué es SATPort.Mcp y qué problema resuelve?

En México, el SAT fiscaliza de forma automatizada los comprobantes fiscales digitales (**CFDI 4.0**). Cualquier diferencia entre los XML emitidos/recibidos, los Complementos de Pago (**REP 2.0**) y las declaraciones mensuales puede derivar en cartas invitación, rechazo de deducciones o restricción temporal de los Certificados de Sello Digital (**CSD**, Art. 17-H Bis CFF).

El problema de pedirle directamente a un LLM que "revise tus facturas" es doble:
1. **Alucinaciones aritméticas:** los modelos de lenguaje no son motores contables deterministas y cometen errores al sumar miles de centavos o cruzar decenas de UUIDs.
2. **Privacidad fiscal (LFPDPPP):** subir XMLs reales con RFCs, nóminas y montos a servicios de terceros expone datos confidenciales.

**SATPort.Mcp** resuelve ambos problemas actuando como un **puente determinista local**: el agente IA razona en lenguaje natural y decide qué auditar, pero **todo el parseo XML, la aritmética en `decimal` exacto, la validación de catálogos SAT y el cruce PPD ↔ REP 2.0 ocurren en código C# compilado dentro de tu máquina**, devolviendo al agente un JSON estructurado y auditable.

---

## 2. Cómo Funciona el MCP (Flujo de Ejecución)

```text
Usuario (Lenguaje Natural: "Ejecuta el cierre mensual de IVA de noviembre")
        │
        ▼
Cliente MCP (Antigravity / Claude Desktop / GitHub Copilot)
        │  JSON-RPC 2.0 vía stdin/stdout (Community) o Streamable HTTP (Pro)
        ▼
SATPort.Mcp.Server.Stdio  ──(logs estrictos a stderr)──▶ Diagnóstico local
  ├── 4 Tools      (auditar_carpeta_cfdi, conciliar_ppd_complementos, validar_coherencia_fiscal, verificar_estatus_sat)
  ├── 2 Resources  (sat://catalogos/regimenes-fiscales, sat://catalogos/motivos-cancelacion)
  └── 1 Prompt     (cierre-mensual-iva)
        │
        ▼
SATPort.Mcp.Application   (Parser CFDI 4.0 anti-XXE + Casos de Uso deterministas)
        │
        ├──▶ SATPort.Mcp.Domain         (Entidades inmutables, solo decimal, Catálogos SAT 4.0)
        └──▶ SATPort.Mcp.Infrastructure (Guardia AllowedDirectories, Lector XML/ZIP, Cliente SOAP SAT + Polly)
```

### Reglas de Ingeniería No Negociables
- **Precisión financiera absoluta:** todos los importes (`SubTotal`, `Descuento`, `Total`, `IVA`, `ISR`, `IEPS`, saldos insolutos) usan exclusivamente `decimal`. Está prohibido usar `double` o `float`.
- **Transporte `stdio` limpio:** `stdout` se reserva al 100% para tramas JSON-RPC 2.0. Todo `ILogger` se redirige a `stderr` mediante `LogToStandardErrorThreshold = LogLevel.Trace`.
- **Compilación estricta:** `<Nullable>enable</Nullable>` y `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` en toda la solución.

---

## 3. Arquitectura de la Solución (`SATPort.Mcp.slnx`)

| Proyecto | Responsabilidad | Dependencias |
| :--- | :--- | :--- |
| `src/SATPort.Mcp.Domain` | Modelos inmutables (`CfdiComprobante`, `AuditoriaCarpetaResultado`, `ConciliacionPpdResultado`, `ValidacionCoherenciaResultado`, `EstatusSatResultado`) y catálogos oficiales SAT (`RegimenesFiscalesCatalogo`, `MotivosCancelacionCatalogo`). | **Ninguna** |
| `src/SATPort.Mcp.Application` | Parser seguro de Anexo 20 (`Cfdi40XmlParser`), casos de uso (`AuditarCarpetaCfdiUseCase`, `ConciliarPpdComplementosUseCase`, `ValidarCoherenciaFiscalUseCase`, `VerificarEstatusSatUseCase`) e interfaces desacopladas (`IDirectoryAccessGuard`, `ICfdiFileReader`, `ICfdiParser`, `ISatConsultaClient`). | `Domain` |
| `src/SATPort.Mcp.Infrastructure` | Guardia anti-Path Traversal (`AllowedDirectoryGuard`), lector streaming de `.xml` y `.zip` (`FileSystemCfdiReader`) y cliente SOAP SAT resiliente (`SatConsultaSoapClient` con `Microsoft.Extensions.Http.Resilience` / Polly). | `Application` |
| `src/SATPort.Mcp.Server.Stdio` | Host consola MCP (`ModelContextProtocol v2.4.0` + `Microsoft.Extensions.Hosting`) con transporte `stdio`, 4 tools, 2 resources y 1 prompt. | `Application`, `Infrastructure` |
| `tests/SATPort.Mcp.UnitTests` | Suite `xUnit`: precisión decimal, catálogos SAT, coherencia fiscal Anexo 20, conciliación PPD vs REP 2.0, cliente SOAP + Polly + XXE, Path Traversal y benchmark de 1,000 XMLs `< 1.5s`. | Proyectos `src/` |
| `tests/SATPort.Mcp.IntegrationTests` | Prueba extremo a extremo del binario `SATPort.Mcp.Server.Stdio` sobre JSON-RPC 2.0 `stdio` (`initialize`, `tools/list`, `resources/list`, `prompts/list`, `tools/call`, `resources/read`, `prompts/get` y limpieza de `stdout`). | `Server.Stdio` |
| `samples/cfdi-40-fixtures` | 5 XMLs CFDI 4.0 base anonimizados (Ingreso PUE, Ingreso PPD con retenciones, Egreso, Pago REP 2.0, Nómina 1.2). | — |
| `samples/cfdi-40-casos-auditoria` | 7 XMLs CFDI 4.0 de auditoría Sprint 2 (PPD sin REP, PPD liquidada en 2 parcialidades, factura incoherente `PUE+99`/`CFDI40161`, descuadre aritmético y REP huérfano). | — |

---

## 4. Capacidades y Primitivas MCP (Sprint 2 Completado)

### 4.1 Herramientas (`[McpServerTool]` — 4 Tools)
1. **`auditar_carpeta_cfdi`** (`ReadOnly=true`, `Idempotent=true`, `OpenWorld=false`):
   - **Parámetros:** `rutaDirectorio` (`string`), `incluirSubcarpetas` (`bool`, default `true`), `rfcContribuyente` (`string?`, opcional).
   - Escanea `.xml` y `.zip` dentro de `AllowedDirectories`, clasifica `I/E/P/N/T`, valida CFDI 4.0, acumula importes e impuestos en `decimal`, detecta `UUID_DUPLICADO` y bloquea XXE/corruptos sin abortar el lote.
2. **`conciliar_ppd_complementos`** (`ReadOnly=true`, `Idempotent=true`, `OpenWorld=false`):
   - **Parámetros:** `rutaDirectorio` (`string`), `rfcReceptor` (`string`).
   - Cruza facturas recibidas tipo `I` con `MetodoPago="PPD"` dirigidas a `rfcReceptor` contra `pago20:DoctoRelacionado` (`IdDocumento`) de CFDIs tipo `P`.
   - Clasifica en `SIN_REP`, `PARCIAL`, `LIQUIDADA` y `SOBREPAGO`; audita `ImpSaldoAnt - ImpPagado == ImpSaldoInsoluto` (tolerancia `0.01`), continuidad de `NumParcialidad`, operaciones multimoneda (`MonedaDR`/`MonedaP`/`EquivalenciaDR`) y `COMPLEMENTO_HUERFANO`.
3. **`validar_coherencia_fiscal`** (`ReadOnly=true`, `Idempotent=true`, `OpenWorld=false`):
   - **Parámetros:** `rutaArchivoXml` (`string`).
   - Valida acceso vía `IDirectoryAccessGuard.ValidateAndNormalizeFile()` y audita reglas Anexo 20: versión `4.0`, timbre fiscal, catálogos `c_RegimenFiscal` / `c_UsoCFDI`, matriz `UsoCFDI ↔ RegimenFiscalReceptor` (`CFDI40161`), congruencia de tipo de persona del RFC, `PUE` con `FormaPago != "99"`, `PPD` con `FormaPago == "99"`, invariantes `P`/`N`/`T` y cuadre aritmético (`<= 0.01m`), evitando doble resta de ISR en Nómina 1.2.
4. **`verificar_estatus_sat`** (`ReadOnly=true`, `Idempotent=true`, `OpenWorld=true`):
   - **Parámetros:** `uuid` (`string`), `rfcEmisor` (`string`), `rfcReceptor` (`string`), `total` (`decimal`).
   - Construye la expresión impresa estándar SAT (`?re=...&rr=...&tt=...&id=...`, escapando `&` en RFCs y formateando `total` en `InvariantCulture`), consulta vía SOAP 1.1 `https://consultaqr.facturaelectronica.sat.gob.mx/ConsultaCFDIService.svc` con Polly (reintento exponencial con jitter + *Circuit Breaker* + timeouts) y parsea la respuesta con `XmlReader` anti-XXE devolviendo `CodigoEstatus`, `Estado`, `EsCancelable`, `EstatusCancelacion`, `ValidacionEFOS` y su interpretación Art. 69-B.

### 4.2 Recursos (`[McpServerResource]` — 2 Resources)
- **`sat://catalogos/regimenes-fiscales`** (`application/json`): expone las 19 claves vigentes de `c_RegimenFiscal` (`601`–`626`) y las 24 claves de `c_UsoCFDI` con la matriz completa de combinaciones permitidas (`CFDI40161`).
- **`sat://catalogos/motivos-cancelacion`** (`application/json`): expone las 4 claves vigentes de `c_MotivoCancelacion` (`01`, `02`, `03`, `04`), reglas de sustitución de UUID (`FolioSustitucion` + `TipoRelacion="04"`), plazos legales (Art. 29-A CFF) y aceptación del receptor (3 días hábiles vía Buzón Tributario).

### 4.3 Prompts (`[McpServerPrompt]` — 1 Prompt)
- **`cierre-mensual-iva`** (`rutaDirectorio`, `rfcContribuyente`, `periodo`): plantilla de auditoría estructurada que instruye al agente a ejecutar secuencialmente `auditar_carpeta_cfdi` → `conciliar_ppd_complementos` → `validar_coherencia_fiscal` → `verificar_estatus_sat`, calcular IVA bajo **base flujo de efectivo (Art. 1-B, 5 y 11 LIVA)**, segregar IVA retenido y nómina, y emitir matriz de riesgos fiscales con descargo profesional obligatorio.

### 4.4 Roadmap — Sprints 3 y 4
- **Sprint 3 (Empaquetado Open Source Community):** `dotnet tool install -g SATPort.Mcp`, documentación pública y diagramas de secuencia.
- **Sprint 4 (Edición Pro / SaaS B2B):** `SATPort.Mcp.Server.Http` (`Streamable HTTP` sobre ASP.NET Core), OAuth 2.1 / API Key, Descarga Masiva SAT v1.5 con `e.firma` (`.cer`/`.key`), cruce continuo Art. 69/69-B y operación multi-RFC en Docker BYOC.

---

## 5. Seguridad, Cumplimiento LFPDPPP y Guardrails

1. **Zero-Trust Local (Edición Community):** ningún XML, RFC ni monto sale hacia servidores de terceros; la única conexión saliente opcional es la consulta SOAP directa al servicio público oficial del SAT (`ConsultaCFDIService.svc`) al invocar `verificar_estatus_sat`.
2. **Prevención de Path Traversal y Symlinks (`AllowedDirectoryGuard`):** toda ruta de carpeta o archivo se normaliza con `Path.GetFullPath()`, valida límites exactos de separador de directorio (bloqueando prefijos hermanos engañosos) y resuelve enlaces simbólicos. Si `AllowedDirectories` está vacío, **se deniega todo acceso por defecto**.
3. **Protección Anti-XXE (`Cfdi40XmlParser` y `SatConsultaSoapClient`):** todos los `XmlReader` se crean con `DtdProcessing.Prohibit`, `XmlResolver = null` y `MaxCharactersFromEntities = 0`. Cualquier intento DTD/XXE se rechaza con código `XXE_DTD_PROHIBIDO`.
4. **Protección contra Zip Bombs y archivos gigantes:** límites configurables (`MaxXmlBytes = 10 MB`, `MaxZipEntriesPerArchive = 10,000`) y descarte de metadatos `__MACOSX/`.
5. **Resiliencia ante intermitencias del SAT:** `SatConsultaSoapClient` usa `Microsoft.Extensions.Http.Resilience` (Polly) y encapsula errores de red/HTTP/SOAP en `EstatusSatResultado` con `ConsultaExitosa = false` sin interrumpir el flujo JSON-RPC del servidor MCP.

---

## 6. Alcance Real y Limitaciones Conocidas

| Dimensión | Qué SÍ hace | Qué NO hace (Limitación explícita) |
| :--- | :--- | :--- |
| **Naturaleza Fiscal** | Auditoría técnica determinista, clasificación, sumas exactas, conciliación PPD vs REP 2.0, validación Anexo 20 y consulta de estatus SAT. | **No sustituye a un Contador Público Certificado ni emite dictámenes fiscales con validez legal ante el SAT.** |
| **Operaciones con el SAT (Community)** | Lee archivos locales `.xml`/`.zip` y consulta estatus público + `ValidacionEFOS` vía SOAP oficial. | **No timbra, no cancela CFDIs, no presenta declaraciones mensuales ni almacena `e.firma`/CSD** (Descarga Masiva con `e.firma` corresponde a Sprint 4 / Pro). |
| **Versiones CFDI** | Valida y audita **CFDI 4.0 (Anexo 20)**, Pagos 2.0 y Nómina 1.2. | Comprobantes legados **CFDI 3.3** se reportan como `VERSION_NO_40`; no incluye aún complementos especializados como Carta Porte 3.1 o Comercio Exterior. |
| **Disponibilidad SAT** | 100% offline para `auditar_carpeta_cfdi`, `conciliar_ppd_complementos`, `validar_coherencia_fiscal` y recursos de catálogos. | `verificar_estatus_sat` depende de la disponibilidad del portal SOAP oficial del SAT. |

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
