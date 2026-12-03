# Dictamen Técnico, de Seguridad, Precisión Fiscal y Confiabilidad — `SATPort.Mcp` (Sprint 2)

> **Proyecto:** `SATPort.Mcp` (`sat-mcp`, versión `v0.2.0-sprint2`)  
> **Stack:** `.NET 11.0` / `C# 15` | `ModelContextProtocol v2.4.0` | `Microsoft.Extensions.Http.Resilience v11.0.1` (Polly)  
> **Rol Emisor:** Supervisor Técnico, Auditor de Calidad/Seguridad y Evaluador de Confiabilidad  
> **Documentos Consolidados:**  
> - `docs/VIABILIDAD_MERCADO_Y_SERVICIOS_SAT.md` (`@investigador`)  
> - `docs/ESPECIFICACION_FISCAL_Y_GUIA_TESTEO.md` (`@contador`)  
> - Implementación Sprint 2 en `src/`, `tests/` y `samples/` (`@desarrollador`)  
> - Auditoría estática, cobertura Coverlet y ejecución empírica JSON-RPC 2.0 `stdio` en vivo (`@supervisor`)

---

## 1. Veredicto Ejecutivo

| Veredicto Sprint 2 | Calificación Global Ponderada | Estado para Uso en Despachos Contables |
| :--- | :---: | :--- |
| **APROBADO (GO — Cierre Sprint 2)** | **9.1 / 10** | **GO para Pre-Auditoría Fiscal Local y Pilotos Controlados (*Shadow Close*)**;<br>**NO-GO como sustituto autónomo del Contador Público o para declaraciones sin conciliación bancaria/SAT.** |

**Conclusión ejecutiva:** `SATPort.Mcp v0.2.0-sprint2` cumple al **100%** los criterios técnicos, de seguridad y de precisión fiscal definidos en el Plan Maestro para el Sprint 2. La arquitectura limpia está intacta, toda la aritmética financiera opera estrictamente en `decimal` (`0` ocurrencias de `double`/`float`), las **4 herramientas**, **2 recursos** y **1 prompt** operan sin fricciones sobre JSON-RPC 2.0 `stdio` con `stdout` completamente limpio, la cobertura de pruebas unitarias alcanza **92.11% de líneas** (superando ampliamente el umbral `>= 85%`) y el rendimiento en lotes de **1,000 XMLs (~256 ms)** supera por casi 6× la meta de `< 1.5 s`.

Durante la auditoría se detectaron **1 bug real de despliegue (`ContentRootPath` en `Program.cs`) y 2 casos límite fiscales en `ConciliarPpdComplementosUseCase.cs`**, todos reportados a `@desarrollador`, corregidos y re-verificados empíricamente antes de emitir el presente dictamen.

---

## 2. Cuadro de Calificaciones Fundamentadas de Confiabilidad

| Dimensión Evaluada | Peso | Calificación | Evidencia Principal y Fundamento |
| :--- | :---: | :---: | :--- |
| **1. Confiabilidad Técnica e Ingeniería** | 25% | **9.6 / 10** | Clean Architecture estricta (`Domain` sin dependencias, `Application` solo `Domain`), `Nullable=enable`, `TreatWarningsAsErrors=true`, `0` warnings / `0` errors en `Release`, `0` `double`/`float`, `75/75` UnitTests + `1/1` IntegrationTest en verde, **92.11%** cobertura de líneas (**94.41%** en `Application`, **94.33%** en `Domain`), benchmark de `1,000` XMLs en **~256 ms** (`< 1,500 ms`). |
| **2. Seguridad y Cumplimiento LFPDPPP** | 25% | **9.4 / 10** | Procesamiento 100% local Zero-Trust (Community), anti-XXE estricto (`DtdProcessing.Prohibit`, `XmlResolver = null`, `MaxCharactersFromEntities = 0`, límites de caracteres) en **ambos** lectores XML (`Cfdi40XmlParser` y `SatConsultaSoapClient`), anti-Path Traversal + symlinks + bloqueo por defecto si `AllowedDirectories` está vacío (`AllowedDirectoryGuard`), límites anti-Zip Bomb (`10 MB`/XML, `10,000` entradas/ZIP) y `stdout` puro (logs estrictos a `stderr`). Descuenta 0.6 pts porque en uso real el JSON resumido entra al contexto del LLM cliente (requiere política *zero data retention* del despacho bajo LFPDPPP 2025 / SABG). |
| **3. Precisión Fiscal y Normativa CFDI 4.0** | 25% | **9.3 / 10** | Fidelidad exacta al Anexo 20 vigente: **19** claves `c_RegimenFiscal`, **24** claves `c_UsoCFDI` con matriz `CFDI40161` completa (`G02`+`616` permitido, `D01–D10` bloqueado en `626` RESICO / `621` / PM, `CN01` exclusivo `605`), **4** motivos de cancelación (`01–04`), reglas `PUE != 99` / `PPD == 99`, invariantes `P`/`N`/`T`, tolerancia `0.01m` sin doble resta de ISR en Nómina 1.2, conciliación PPD vs REP 2.0 (`SIN_REP`, `PARCIAL`, `LIQUIDADA`, `SOBREPAGO`, parcialidades, multimoneda incluyendo `USD→USD` y huérfanos) y prompt `cierre-mensual-iva` en flujo de efectivo (Art. 1-B, 5 y 11 LIVA). Descuenta 0.7 pts por complementos aún fuera de alcance en Sprint 2 (`implocal:ImpuestosLocales`, Carta Porte 3.1, Comercio Exterior). |
| **4. Resiliencia e Integración SAT (SOAP)** | 15% | **9.0 / 10** | Alineación exacta con el contrato empírico de `ConsultaCFDIService.svc` (SOAP 1.1, `SOAPAction` con comillas, `text/xml; charset=utf-8`, `XElement`, RFC con `&` validado en vivo contra producción SAT sin error `601`, `i:nil` / nodos vacíos, códigos `ValidacionEFOS` `200`/`201` y `100–104`). Polly (`AddStandardResilienceHandler`) verificado tanto en unit tests (reintento ante `503`) como en vivo (reintento exponencial + apertura de *Circuit Breaker* sin romper el canal JSON-RPC). Descuenta 1.0 pt por ausencia aún de caché local TTL por `(UUID, Total)` y control de concurrencia para lotes masivos de consultas SOAP. |
| **5. Viabilidad Comercial (México 2026)** | 10% | **8.2 / 10** | Diferenciador real verificable frente a incumbentes rígidos (CONTPAQi, ezaudita, AdminXML) y MCPs OSS ligeros en Python/Node: motor `.NET 11` batch (~256 ms/1,000 XMLs) + conciliación determinista PPD/REP + guardrails enterprise. Viable como **Open-Core B2B de nicho alto valor** (`$490 / $1,490 / $4,900+ MXN/mes`), pero condicionado a cerrar la brecha UX para contadores tradicionales (onboarding cero-código / `Streamable HTTP` + Docker BYOC para no custodiar `e.firma` en nube externa) e incluir cruce local CSV Art. 69-B en Community. |
| **Calificación Global Ponderada** | **100%** | **9.1 / 10** | **Sólida para cierre de Sprint 2 y arranque de Sprint 3 (empaquetado Community + pilotos reales).** |

---

## 3. Auditoría Independiente de Ingeniería, Seguridad y Contratos

### 3.1 Revisión Estructural y de Calidad del Código (`src/` y `tests/`)

| Control Verificado | Resultado | Detalle Auditado |
| :--- | :---: | :--- |
| **Clean Architecture** | **PASS** | `SATPort.Mcp.Domain.csproj`: **0** referencias de proyecto o NuGet. `Application`: solo `Domain`. `Infrastructure`: `Application` + `Microsoft.Extensions.Http.Resilience v11.0.1` (`0` warnings `NU1510`). `Server.Stdio`: `Application`, `Infrastructure`, `Microsoft.Extensions.Hosting v11.0.0`, `ModelContextProtocol v2.4.0`. |
| **Cero punto flotante en lógica financiera** | **PASS** | `grep -rnE '\b(double\|float)\b' src/` → **0 coincidencias**. Todos los importes, impuestos, saldos insolutos y tolerancias (`0.01m`) usan `decimal`. |
| **Tipos inmutables y nulabilidad estricta** | **PASS** | `Directory.Build.props`: `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, `<Deterministic>true</Deterministic>`. Todos los DTOs de Dominio son `public sealed record`. |
| **Protección Anti-XXE (Parser CFDI + SOAP)** | **PASS** | `Cfdi40XmlParser.cs` y `SatConsultaSoapClient.cs` instancian `XmlReaderSettings` con `DtdProcessing = DtdProcessing.Prohibit`, `XmlResolver = null`, `MaxCharactersFromEntities = 0` y `MaxCharactersInDocument` acotado (`10M` CFDI / `1M` SOAP). Rechazo explícito con `XXE_DTD_PROHIBIDO`. |
| **Protección Anti-Path Traversal y Symlinks** | **PASS** | `AllowedDirectoryGuard.cs` valida carpetas (`ValidateAndNormalizeDirectory`) y archivos (`ValidateAndNormalizeFile`) con `Path.GetFullPath()`, delimitador exacto de separador (impidiendo prefijos hermanos engañosos), `ResolveLinkTarget(returnFinalTarget: true)` y denegación total si `AllowedDirectories` está vacío. |
| **Limpieza de `stdout` / Logging a `stderr`** | **PASS** | `0` llamadas a `Console.Write*` / `Console.Out` en `src/`. `Program.cs` configura `builder.Logging.ClearProviders()` + `AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace)`. |
| **Alineación Contrato SOAP (`@investigador`)** | **PASS** | Endpoint `https://consultaqr.facturaelectronica.sat.gob.mx/ConsultaCFDIService.svc`, `SOAPAction: "http://tempuri.org/IConsultaCFDIService/Consulta"`, `Content-Type: text/xml; charset=utf-8`, `XElement`, formato `tt` `InvariantCulture` (`0` o `0.00####`), manejo de `&` en RFC y nodos `nillable` / `i:nil="true"`. |
| **Alineación Reglas Fiscales (`@contador`)** | **PASS** | 19 regímenes (`601–626`), 24 `UsoCFDI`, matriz `CFDI40161`, 4 motivos cancelación (`01–04`), 14 reglas de coherencia (`validar_coherencia_fiscal`), sin doble resta ISR en Nómina 1.2, estados PPD (`SIN_REP`/`PARCIAL`/`LIQUIDADA`/`SOBREPAGO`), continuidad parcialidades, multimoneda, huérfanos y prompt `cierre-mensual-iva` en flujo de efectivo. |
| **Aislamiento de workspace** | **PASS** | `trading-bot-pro` verificado intacto (`0` cambios). Fixtures base de Sprint 1 (`samples/cfdi-40-fixtures/`) preservados intactos; 7 nuevos fixtures de Sprint 2 aislados en `samples/cfdi-40-casos-auditoria/`. |

### 3.2 Hallazgos Detectados en Supervisión y Remediados Antes del Cierre

Durante la auditoría cruzada y pruebas en vivo se detectaron **3 defectos reales** que fueron devueltos a `@desarrollador` (mensaje `#12`), corregidos (`#13`) y re-verificados empíricamente:

1. **[RESUELTO — Severidad Alta] Carga fallida de `appsettings.json` por `ContentRootPath` por defecto (`Program.cs`):**
   - *Problema detectado en vivo:* `Host.CreateApplicationBuilder(args)` fijaba `ContentRootPath` al directorio de trabajo del proceso cliente (`Directory.GetCurrentDirectory()`). Al arrancar el servidor desde otro directorio (escenario estándar en Antigravity o Claude Desktop), se ignoraba el `appsettings.json` junto al binario, descartando `SatPort`/`SatConsulta` y los filtros `Logging:LogLevel`, lo que provocaba un volcado de **96,181 bytes** de logs HTTP/Polly en `stderr` ante fallos de red (riesgo de saturar el búfer de tubería de 64 KB en clientes MCP).
   - *Corrección verificada:* Cambio a `Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = args, ContentRootPath = AppContext.BaseDirectory })` + prueba de integración arrancando desde `WorkingDirectory = Path.GetTempPath()`. En la re-verificación desde `/tmp`, desapareció por completo el ruido `info: System.Net.Http.HttpClient` y `info: Microsoft.Hosting.Lifetime`.
2. **[RESUELTO — Severidad Media] Omisión de alerta `PAGO_MONEDA_EXTRANJERA` en operaciones `USD → USD` (`ConciliarPpdComplementosUseCase.cs`):**
   - *Problema detectado:* Anteriormente solo se emitía `PAGO_MONEDA_EXTRANJERA` cuando `MonedaDR != MonedaP`. Una factura en `USD` pagada en `USD` quedaba sin aviso para validación de tipo de cambio DOF / fluctuación cambiaria (Art. 8 LISR).
   - *Corrección verificada:* Ahora se emite `PAGO_MONEDA_EXTRANJERA` (`INFO`) siempre que `MonedaDR != "MXN" || MonedaP != "MXN"`, respaldado con prueba unitaria dedicada.
3. **[RESUELTO — Severidad Media] Umbral permisivo para saldo insoluto negativo (`ConciliarPpdComplementosUseCase.cs`):**
   - *Problema detectado:* La condición `dr.ImpSaldoInsoluto < -ToleranciaSaldoSat` permitía un saldo insoluto de `-0.01m` sin clasificarlo como `SOBREPAGO`.
   - *Corrección verificada:* Cambiado a `dr.ImpSaldoInsoluto < 0m` con prueba unitaria específica (`-0.01m` → `SOBREPAGO`).

---

## 4. Evidencia de Verificación Empírica Independiente

Todas las pruebas siguientes fueron ejecutadas directamente por el Supervisor sobre la configuración `Release`:

### 4.1 Compilación, Suite de Pruebas y Rendimiento

- **Compilación (`dotnet build SATPort.Mcp.slnx -c Release --no-restore`):**
  - Resultado: **`Compilación correcta. 0 Advertencia(s), 0 Errores`** (`0.26 s`).
  - *Nota técnica del entorno:* En entornos sin acceso directo a `api.nuget.org` o tras proxy con certificado no presente en Keychain macOS, `dotnet restore` dispara `NU1900` por `NuGetAudit` al estar activo `TreatWarningsAsErrors=true`; restaurando con caché local (`-p:NuGetAudit=false`) o en equipos con acceso estándar a NuGet compila limpio con `0` warnings.
- **Suite de Pruebas (`dotnet test SATPort.Mcp.slnx -c Release --no-build`):**
  - `SATPort.Mcp.UnitTests`: **`75 / 75 Passed`** (`0 Failed`, `0 Skipped`, duración `308 ms`).
    - Benchmark `Ejecutar_Benchmark1000Xmls_CompletaEnMenosDe1500Milisegundos`: **Passed en `256 ms`** (meta Plan Maestro: `< 1,500 ms`).
  - `SATPort.Mcp.IntegrationTests`: **`1 / 1 Passed`** (`0 Failed`, `0 Skipped`, duración `547 ms`) — valida extremo a extremo los 4 tools, 2 resources, 1 prompt, bloqueo Path Traversal, carga de `appsettings.json` desde `Path.GetTempPath()` y `stdout` 100% limpio.

### 4.2 Cobertura Independiente (`XPlat Code Coverage` / Cobertura XML)

| Proyecto / Componente Clave | Cobertura de Líneas (UnitTests) | Cobertura de Ramas (UnitTests) | Cobertura en IntegrationTests | Umbral Plan Maestro |
| :--- | :---: | :---: | :---: | :---: |
| **Total Solución (`UnitTests`)** | **92.11%** (`1,845 / 2,003`) | **81.43%** | `70.69%` | `>= 85%` (**SUPERADO**) |
| `SATPort.Mcp.Domain` | **94.33%** | 71.42% | 91.37% | `>= 85%` |
| — `RegimenesFiscalesCatalogo` | **95.5%** | 66.7% | 92.0% | `>= 85%` |
| — `MotivosCancelacionCatalogo` | **94.9%** | 83.3% | 87.2% | `>= 85%` |
| `SATPort.Mcp.Application` | **94.41%** | 82.85% | 61.69% | `>= 85%` |
| — `ValidarCoherenciaFiscalUseCase` | **99.6%** | 88.6% | 27.9% | `>= 85%` |
| — `ConciliarPpdComplementosUseCase` | **98.9%** | 96.0% | 65.6% | `>= 85%` |
| — `VerificarEstatusSatUseCase` | **97.6%** | 92.8% | 70.7% | `>= 85%` |
| — `AuditarCarpetaCfdiUseCase` | **91.5%** | 80.8% | 81.7% | `>= 85%` |
| — `Cfdi40XmlParser` | **84.4%** | 69.6% | 79.3% | — |
| `SATPort.Mcp.Infrastructure` | **90.90%** | 84.82% | 57.57% | `>= 85%` |
| — `SatConsultaSoapClient` | **96.1%–100.0%** | 90.4%–100.0% | 54.2% | `>= 85%` |
| — `SatServiceCollectionExtensions` | **100.0%** | 75.0% | 96.4% | `>= 85%` |
| `SATPort.Mcp.Server.Stdio` | **77.43%** *(Program.cs excluido en unit)* | 33.33% | **100.00%** *(incl. Program.cs)* | — |

### 4.3 Prueba Real en Vivo JSON-RPC 2.0 `stdio` (Binario `Release` desde `cwd=/tmp`)

Se lanzó `dotnet src/SATPort.Mcp.Server.Stdio/bin/Release/net11.0/SATPort.Mcp.Server.Stdio.dll` con `SATPORT_ALLOWED_DIRECTORIES` apuntando exclusivamente a `samples/cfdi-40-fixtures` y `samples/cfdi-40-casos-auditoria` y **sin mock de endpoint SAT**:

| Operación JSON-RPC 2.0 | Resultado Empírico Verificado | Estado |
| :--- | :--- | :---: |
| `initialize` + `notifications/initialized` | `serverInfo = { name: "SATPort.Mcp", version: "0.2.0-sprint2" }` | **PASS** |
| `tools/list` | Exactamente **4** herramientas: `auditar_carpeta_cfdi`, `conciliar_ppd_complementos`, `validar_coherencia_fiscal`, `verificar_estatus_sat` | **PASS** |
| `resources/list` | Exactamente **2** recursos: `sat://catalogos/regimenes-fiscales`, `sat://catalogos/motivos-cancelacion` | **PASS** |
| `prompts/list` | Exactamente **1** prompt: `cierre-mensual-iva` | **PASS** |
| `tools/call` → `auditar_carpeta_cfdi` (`cfdi-40-fixtures`) | `totalValidosCfdi40 = 5`, `sumaTotal = 50602.83`, `sumaIvaTrasladado = 7598.32`, `sumaIvaRetenido = 3785.55`, `sumaIsrRetenido = 5699.45` (cuadre exacto al centavo con `@contador`) | **PASS** |
| `tools/call` → `conciliar_ppd_complementos` (`cfdi-40-fixtures`) | `totalFacturasPpd = 1`, `totalPagosParciales = 1`, `montoTotalSaldoInsoluto = 13833.33`, `alertas = 0` | **PASS** |
| `tools/call` → `conciliar_ppd_complementos` (`cfdi-40-casos-auditoria`) | `totalFacturasPpd = 2`, `totalSinComplemento = 1`, `totalLiquidadas = 1`, alertas `['PPD_SIN_COMPLEMENTO', 'COMPLEMENTO_HUERFANO']` | **PASS** |
| `tools/call` → `validar_coherencia_fiscal` (`nomina_12_05.xml`) | `esCoherente = true`, `totalErrores = 0` (confirmada ausencia de doble resta ISR en Nómina 1.2) | **PASS** |
| `tools/call` → `validar_coherencia_fiscal` (`incoherente_pue_forma99_usocfdi.xml`) | `esCoherente = false`, `totalErrores = 2`, códigos `['USOCFDI_INCOMPATIBLE_REGIMEN', 'PUE_CON_FORMA_PAGO_99']` | **PASS** |
| `tools/call` → `validar_coherencia_fiscal` (`incoherente_descuadre_aritmetico.xml`) | `esCoherente = false`, `totalErrores = 1`, código `['DESCUADRE_ARITMETICO_TOTAL']` (`dif = 40.00`) | **PASS** |
| `resources/read` (`regimenes-fiscales` y `motivos-cancelacion`) | JSON válido con `totalRegimenes = 19`, `totalUsosCfdi = 24`, `motivos = ['01', '02', '03', '04']` | **PASS** |
| `prompts/get` (`cierre-mensual-iva`) | Plantilla completa (`4,378` caracteres) con secuencia de 4 herramientas, base flujo de efectivo LIVA Art. 1-B/5/11 y descargo profesional | **PASS** |
| Path Traversal (`auditar_carpeta_cfdi` sobre `/etc`) | Bloqueado con error MCP (`isError = true`), cero fuga de archivos | **PASS** |
| `tools/call` → `verificar_estatus_sat` (en vivo sin mock bajo entorno proxy sandbox) | Polly ejecutó reintentos exponenciales (2.69 s) y abrió *Circuit Breaker* en llamada subsecuente (0.51 s), devolviendo `consultaExitosa = false`, `estado = "Error"`, **sin romper JSON-RPC ni contaminar `stdout`** | **PASS** |
| Verificación SOAP directa contra SAT Producción (`ConsultaCFDIService.svc`, vía `curl` con CA proxy) | Respuesta real `N - 602: Comprobante no encontrado.` / `Estado = "No Encontrado"` (sin `N - 601`) **tanto** para RFC normal (`AAA010101AAA`, `tt=116.00`) **como** para RFC con `&` usando el formato exacto generado por `VerificarEstatusSatUseCase` (`A&amp;B010101AAA`, `tt=0`) | **PASS** |

---

## 5. Consolidación Estratégica (Mercado, Servicios SAT y Protocolo de Testeo)

### 5.1 Mapa de Servicios Web Oficiales del SAT (Política Estricta: Cero Bypass de CAPTCHA)
Consolidando `docs/VIABILIDAD_MERCADO_Y_SERVICIOS_SAT.md`:
- **Aprovechables en Community (sin `e.firma`, públicos y legales):** `ConsultaCFDIService.svc` (ya implementado en Sprint 2), Catálogos/XSD/XSLT Anexo 20, **CSV públicos de Datos Abiertos Art. 69-B (EFOS: Presuntos/Definitivos/Desvirtuados/Sentencia Favorable) y Art. 69 (Incumplidos)**, repositorio público de certificados CSD/PAC (`rdc.sat.gob.mx`), parseo local offline de PDFs de Constancia de Situación Fiscal (CSF) entregados por el usuario, y APIs públicas complementarias de Banxico (FIX) / INEGI (UMA, INPC).
- **Aprovechables en Pro (autenticados con `e.firma`):** Web Service Oficial de **Descarga Masiva CFDI v1.5** (SOAP + XMLDSig RSA-SHA1 + WRAP token en sus 4 endpoints; tope 200,000 CFDI / 1,000,000 Metadata, vigencia 72h).
- **Excluidos por política legal/ética (sin API pública / protegidos por CAPTCHA):** LCO (exclusiva PACs — solo vía conector BYOK con PAC autorizado), Validador de RFC web del SAT, descarga automatizada de CSF / Opinión 32-D y Buzón Tributario. **Cero scraping y cero bypass de CAPTCHAs.**

### 5.2 Viabilidad Comercial y Posicionamiento Open-Core (México 2026)
- **Evaluación honesta:** El mercado mexicano está consolidado (CONTPAQi `$1,790–$16,990/año`, ezaudita `$4,290–$15,690/año`, AdminXML `$0–$2,295/año`, Box Factura `$99–$399/mes`, Syntage `$6,000–$22,000/mes`) y ya existen MCPs OSS tempranos (`itzamna-mx/mcp-sat`, `herramientas-fiscales-mcp`, `Tlaloc MCP`).
- **Ajuste estratégico recomendado para Sprint 3:** Mover el **cruce local puntual de CSV Art. 69-B** a la edición **Community ($0)** para neutralizar a competidores OSS y reservar **Pro** para valor B2B recurrente de alto retorno: `Streamable HTTP` con onboarding 1-clic (sin consola ni JSON manual), Descarga Masiva v1.5 automatizada, **opción Docker Self-Hosted / BYOC** (para despachos que rechazan subir su `e.firma` a nubes externas bajo la **nueva LFPDPPP de marzo 2025**, vigilada por la **SABG** con multas de hasta ~320,000 UMA), monitoreo continuo multi-RFC y exportación a Excel/papeles de trabajo.
- **Precios realistas recomendados (MXN antes de IVA):** PyME `$490/mes` (`$4,900/año`, 3 RFCs), Despacho `$1,490/mes` (`$14,900/año`, 35 RFCs — *sweet spot*) y Enterprise/Docker BYOC desde `$4,900/mes`.

### 5.3 Protocolo de Validación Realista para Despachos (`@contador`)
Antes de usar `SATPort.Mcp` en cierres reales, `docs/ESPECIFICACION_FISCAL_Y_GUIA_TESTEO.md` define:
1. Aislamiento estricto con `SATPORT_ALLOWED_DIRECTORIES` y verificación de rechazo Path Traversal.
2. Batería de **10 escenarios contables reales** (PUE estándar, honorarios PF `612`→PM `601` con 10% ISR + 2/3 IVA en parcialidades, RESICO `626` con 1.25% ISR Art. 113-J LISR, PPD `SIN_REP`, sobrepago/descuadre/USD, `PUE+99`/`PPD+03`, matriz `CFDI40161`, nota de crédito `E`, nómina 1.2 y cancelados/EFOS en vivo).
3. **Prueba paralela (*Shadow Close*)** sobre un mes ya declarado contrastando 4 cifras clave contra el Visor SAT con tolerancia `<= $0.01 MXN` por redondeo Anexo 20.

---

## 6. Riesgos Residuales y Mitigaciones Prioritarias (Sprints 3 y 4)

| # | Riesgo Residual Identificado | Severidad | Impacto Real | Mitigación Recomendada (Sprint 3–4) |
| :-: | :--- | :---: | :--- | :--- |
| **R1** | **Impuestos locales (`implocal:ImpuestosLocales`) no parseados** | **Media** | En facturas de hospedaje (ISH 3%) o construcción (retenciones locales 5 al millar), `validar_coherencia_fiscal` puede reportar falso positivo `DESCUADRE_ARITMETICO_TOTAL`. | Agregar soporte de lectura `implocal:ImpuestosLocales` (`TotaldeTraslados` / `TotaldeRetenciones`) en `Cfdi40XmlParser` en Sprint 3. |
| **R2** | **Ausencia de caché TTL y control de tasa en `verificar_estatus_sat`** | **Media** | Al auditar cierres mensuales con cientos de XMLs, consultar el SOAP del SAT repetidamente por el mismo UUID o en ráfaga puede detonar bloqueos de IP o abrir el *Circuit Breaker*. | Incorporar caché local en memoria/SQLite por `(UUID, Total)` con TTL configurable (ej. 15–60 min) y `SemaphoreSlim` de concurrencia máxima en Sprint 3. |
| **R3** | **Cobertura parcial de Art. 69-B vía SOAP (`ValidacionEFOS`)** | **Media** | `ConsultaCFDIService.svc` suele reportar `200` para proveedores en etapa **Presunto** Art. 69-B y no cubre **No Localizados** Art. 69. | Implementar herramienta Community de cruce masivo local contra CSVs oficiales de Datos Abiertos SAT (Art. 69-B completo + Art. 69) en Sprint 3. |
| **R4** | **Fuga indirecta de datos fiscales hacia el LLM cliente (LFPDPPP 2025)** | **Alta (Operativa)** | Aunque `SATPort.Mcp` es 100% local, el JSON resumido (RFCs, montos, razones sociales) entra al contexto del LLM conectado (Claude/Gemini/OpenAI). | Documentar guía de cumplimiento LFPDPPP 2025 (uso de planes empresariales *zero data retention* o modelos locales) y ofrecer modo opcional de **seudonimización de RFC/Razón Social** en Sprint 3–4. |
| **R5** | **Complementos y versiones fuera de alcance actual** | **Baja-Media** | CFDI 3.3 histórico, Carta Porte 3.1 y Comercio Exterior 2.0 no se validan a profundidad (3.3 se marca como `VERSION_NO_40`). | Mantener explícita la tabla de alcance en `MANUAL_TECNICO.md` y priorizar según demanda de los primeros 5 despachos piloto. |
| **R6** | **Barrera técnica para contadores tradicionales (Windows/Excel)** | **Alta (Comercial)** | Contadores no técnicos no instalarán `.NET 11 SDK` ni editarán `mcp_config.json`. | En Sprint 3 empaquetar `dotnet tool` + binarios *self-contained* firmados; en Sprint 4 priorizar `Streamable HTTP` (OAuth 1-clic) y exportación directa a Excel. |

---

## 7. Criterios Objetivos *Go / No-Go* para Uso Real en Despachos Contables

### 7.1 Decisión Actual: **GO para Pilotos Controlados y Pre-Auditoría Fiscal (Edición Community)**

El sistema **CUMPLE** todos los requisitos para pasar a **Sprint 3 (empaquetado Open Source)** y ser utilizado en **pilotos reales de pre-cierre mensual (*Shadow Close*)** en despachos contables cuando se cumplan las siguientes condiciones operativas:

| Criterio | Estado Actual (`v0.2.0-sprint2`) | Condición Obligatoria de Operación |
| :--- | :---: | :--- |
| Compilación limpia `Release` (`0` warnings / `0` errors) y `0` punto flotante | **CUMPLIDO** | Mantener `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` en CI. |
| Cobertura de pruebas `>= 85%` sobre reglas fiscales y suite de integración JSON-RPC | **CUMPLIDO (`92.11%`)** | Ejecutar `dotnet test -c Release` en cada cambio normativo del Anexo 20. |
| Rendimiento batch (`1,000` XMLs `< 1.5 s`) | **CUMPLIDO (`~256 ms`)** | Mantener lectura *streaming* sin cargar lotes masivos completos en DOM. |
| Guardrails Zero-Trust (anti-XXE, anti-Path Traversal, `stdout` limpio, carga `appsettings.json` independiente de CWD) | **CUMPLIDO** | Configurar siempre `SATPORT_ALLOWED_DIRECTORIES` restringido únicamente a carpetas de trabajo del cliente. |
| Verificación de vigencia SAT + manejo resiliente Polly sin caída de protocolo | **CUMPLIDO** | Verificar que todo CFDI con `ConsultaExitosa = false` sea reintentado antes de cerrar el papel de trabajo. |
| Validación en mes cerrado (*Shadow Close* paralelo vs Visor SAT) | **PENDIENTE DEL DESPACHO** | **Obligatorio antes de confiar en un cierre en vivo:** ejecutar 1 ciclo completo sobre un mes ya declarado verificando `<= $0.01 MXN` de diferencia explicable. |

### 7.2 Condiciones Estrictas de **NO-GO** (Cuándo NO debe usarse ni liberarse)

Se deberá declarar **NO-GO inmediato** si en pruebas con datos reales de un despacho ocurre cualquiera de las siguientes situaciones:
1. Cualquier diferencia aritmética inexplicable `> $0.01 MXN` entre las sumas de `SATPort.Mcp` y los XMLs locales (excluyendo `implocal` documentado).
2. Un solo falso negativo en facturas `PPD` sin REP (`SIN_REP`) que derive en sugerencia de acreditar IVA no pagado, o un falso "Vigente" ante un CFDI `Cancelado` en el SAT.
3. Cualquier acceso exitoso fuera de `SATPORT_ALLOWED_DIRECTORIES` o contaminación de `stdout` con texto no JSON-RPC.
4. Uso en clientes LLM personales/gratuitos sin cláusula de no entrenamiento para clientes con datos fiscales reales sin consentimiento informado (incumplimiento LFPDPPP 2025 / secreto fiscal).
5. Pretender presentar declaraciones mensuales al SAT basándose únicamente en la salida del agente sin conciliación bancaria (Art. 27 frac. III LISR), validación de estricta indispensabilidad, factor de prorrata (Art. 5-C LIVA) y visto bueno de un **Contador Público**.

---

*Dictamen emitido tras auditoría técnica, fiscal, de seguridad y ejecución empírica independiente de Sprint 2 de `SATPort.Mcp` (`v0.2.0-sprint2`).*
