# SATPort.Mcp (`sat-mcp`)

Servidor **Model Context Protocol (MCP)** de auditoría fiscal **CFDI 4.0 (Anexo 20)** y conciliación ante el **SAT (México)** construido en **.NET 11.0 / C# 15** con `ModelContextProtocol v2.4.0` y Clean Architecture.

## Estado Actual — Sprint 2 Completado (`v0.2.0-sprint2`)
- **Arquitectura Limpia (`SATPort.Mcp.slnx`):** `Domain` (cero dependencias), `Application` (solo `Domain`), `Infrastructure`, `Server.Stdio`, `UnitTests` e `IntegrationTests`.
- **Precisión financiera determinista:** todos los montos (`SubTotal`, `Descuento`, `Total`, `IVA`, `ISR`, `IEPS`, saldos insolutos REP 2.0) usan exclusivamente `decimal` (cero `double`/`float`).
- **4 Herramientas MCP (`[McpServerTool]`):**
  1. `auditar_carpeta_cfdi`: escaneo *streaming* de `.xml` y `.zip`, clasificación (`I`, `E`, `P`, `N`, `T`), detección de duplicados UUID, corrupción y ataques XXE.
  2. `conciliar_ppd_complementos`: cruce determinista de facturas recibidas `PPD` contra `pago20:DoctoRelacionado` (`SIN_REP`, `PARCIAL`, `LIQUIDADA`, `SOBREPAGO`, continuidad de parcialidades, multimoneda y complementos huérfanos).
  3. `validar_coherencia_fiscal`: validación de reglas Anexo 20 (`Version == 4.0`, matriz oficial `UsoCFDI ↔ RegimenFiscalReceptor` / `CFDI40161`, `PUE != 99`, `PPD == 99`, invariantes `P`/`N`/`T` y cuadre aritmético `<= 0.01`).
  4. `verificar_estatus_sat`: consulta SOAP 1.1 síncrona a `ConsultaCFDIService.svc` con `Microsoft.Extensions.Http.Resilience` (Polly: reintentos exponenciales + *Circuit Breaker*), parseo anti-XXE y diagnóstico `ValidacionEFOS` (Art. 69-B CFF).
- **2 Recursos MCP (`[McpServerResource]`):**
  - `sat://catalogos/regimenes-fiscales` (`c_RegimenFiscal` 19 claves + matriz `c_UsoCFDI` 24 claves).
  - `sat://catalogos/motivos-cancelacion` (`c_MotivoCancelacion` `01`–`04`, sustitución `TipoRelacion="04"`, plazos Art. 29-A CFF).
- **1 Prompt MCP (`[McpServerPrompt]`):**
  - `cierre-mensual-iva`: orquestación secuencial para pre-cierre de IVA en base flujo de efectivo (Art. 1-B, 5 y 11 LIVA).
- **Seguridad Zero-Trust:** anti-Path Traversal (`AllowedDirectoryGuard`), anti-XXE (`DtdProcessing.Prohibit` + `XmlResolver = null` + `MaxCharactersFromEntities = 0`) en parser CFDI y cliente SOAP, y logging 100% a `stderr` para mantener `stdout` limpio para JSON-RPC 2.0.
- **Pruebas:** suite `xUnit` (UnitTests + IntegrationTests JSON-RPC 2.0 `stdio`) con cobertura `>= 85%` sobre reglas fiscales y benchmark de **1,000 XMLs en < 1.5s**.

## Documentación
Consulta el [Manual Técnico completo](docs/MANUAL_TECNICO.md) para arquitectura detallada, primitivas MCP, seguridad LFPDPPP, limitaciones y configuración en Antigravity.

## Inicio Rápido
```bash
dotnet build SATPort.Mcp.slnx -c Release
dotnet test SATPort.Mcp.slnx -c Release --no-build
```
