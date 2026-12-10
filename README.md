# SATPort.Mcp (`sat-mcp`)

Servidor **Model Context Protocol (MCP)** local-first para auditoría técnica de **CFDI 4.0 (Anexo 20)**, conciliación determinista de pagos **PPD vs. REP 2.0** y verificación oficial de estatus ante el **SAT (México)**, construido en **.NET 11.0 / C# 15** con `ModelContextProtocol v2.4.0` y **Clean Architecture**.

> **Principio Rector:** Toda la lógica contable, aritmética y fiscal se ejecuta de forma **100% determinista en `decimal`** (cero punto flotante `double`/`float`) y **local Zero-Trust** — el LLM cliente únicamente orquesta las herramientas y resume dictámenes estructurados.

---

## Arquitectura (Clean Architecture)

```mermaid
flowchart TB
    Client["Cliente MCP (Antigravity / Claude / MCP Inspector)"] -->|JSON-RPC 2.0 stdio| Stdio["SATPort.Mcp.Server.Stdio\nTools · Resources · Prompts"]
    Stdio --> App["SATPort.Mcp.Application\nUse Cases · Parser CFDI 4.0"]
    Stdio --> Infra["SATPort.Mcp.Infrastructure\nFileSystem · AllowedDirectoryGuard · SAT SOAP + Polly"]
    App --> Domain["SATPort.Mcp.Domain\nModelos Inmutables · Catálogos SAT (0 dependencias)"]
    Infra --> App
```

| Capa | Proyecto | Responsabilidad |
| :--- | :--- | :--- |
| **Domain** | `src/SATPort.Mcp.Domain` | Modelos inmutables (`sealed record`), aritmética `decimal` y catálogos oficiales SAT (`c_RegimenFiscal`, `c_UsoCFDI` / `CFDI40161`, `c_MotivoCancelacion`). Cero dependencias externas. |
| **Application** | `src/SATPort.Mcp.Application` | Parser *streaming* CFDI 4.0 anti-XXE (`Cfdi40XmlParser`) y los 4 casos de uso fiscales puros. Depende únicamente de `Domain`. |
| **Infrastructure** | `src/SATPort.Mcp.Infrastructure` | Lectura segura de `.xml`/`.zip` (`FileSystemCfdiReader`), guardián anti-Path Traversal (`AllowedDirectoryGuard`) y cliente SOAP 1.1 oficial al SAT con Polly (`Microsoft.Extensions.Http.Resilience`). |
| **Server.Stdio** | `src/SATPort.Mcp.Server.Stdio` | Exposición de primitivas MCP sobre `stdio` (con logging estricto a `stderr` para mantener `stdout` limpio para JSON-RPC 2.0). |
| **Tests** | `tests/SATPort.Mcp.UnitTests` & `IntegrationTests` | Suite `xUnit` (reglas fiscales, seguridad, benchmark de 1,000 XMLs en `< 1.5 s` y pruebas E2E sobre protocolo JSON-RPC `stdio`). |

---

## Primitivas MCP Disponibles (`v0.2.0-sprint2`)

### 4 Herramientas (`[McpServerTool]`)
1. **`auditar_carpeta_cfdi`**: Escaneo *streaming* de archivos `.xml` y `.zip`, clasificación por tipo (`I`, `E`, `P`, `N`, `T`), detección de UUIDs duplicados, XML corruptos e intentos XXE, con sumas exactas al centavo.
2. **`conciliar_ppd_complementos`**: Cruce determinista entre facturas `PPD` y complementos `pago20:DoctoRelacionado` (`SIN_REP`, `PARCIAL`, `LIQUIDADA`, `SOBREPAGO`, continuidad de parcialidades, alertas multimoneda y complementos huérfanos).
3. **`validar_coherencia_fiscal`**: Validación normativa del Anexo 20 (`Version == 4.0`, matriz `CFDI40161` `UsoCFDI ↔ RegimenFiscalReceptor`, `PUE != 99`, `PPD == 99`, invariantes `P`/`N`/`T`, Nómina 1.2 sin doble resta de ISR y cuadre aritmético `<= $0.01`).
4. **`verificar_estatus_sat`**: Consulta SOAP 1.1 síncrona al servicio público oficial del SAT (`ConsultaCFDIService.svc`) con reintentos exponenciales y *Circuit Breaker* (Polly), parseo anti-XXE y diagnóstico `ValidacionEFOS` (Art. 69-B CFF).

### 2 Recursos (`[McpServerResource]`)
- `sat://catalogos/regimenes-fiscales`: Catálogo `c_RegimenFiscal` (19 claves) y matriz `c_UsoCFDI` (24 claves).
- `sat://catalogos/motivos-cancelacion`: Catálogo `c_MotivoCancelacion` (`01`–`04`), sustitución `TipoRelacion="04"` y plazos Art. 29-A CFF.

### 1 Prompt (`[McpServerPrompt]`)
- `cierre-mensual-iva`: Flujo guiado secuencial para pre-cierre mensual de IVA en base flujo de efectivo (Art. 1-B, 5 y 11 LIVA).

---

## Seguridad Zero-Trust y Cumplimiento
- **Aislamiento de directorios (`AllowedDirectoryGuard`):** Denegación total por defecto si `SATPORT_ALLOWED_DIRECTORIES` está vacío; normalización contra Path Traversal y resolución de *symlinks*.
- **Protección Anti-XXE:** `DtdProcessing.Prohibit`, `XmlResolver = null` y `MaxCharactersFromEntities = 0` tanto en el parser CFDI como en el cliente SOAP.
- **Protección Anti-Zip Bomb:** Límites estrictos de tamaño por XML (`10 MB`) y entradas por archivo `.zip` (`10,000`).
- **Sin secretos ni scraping:** No almacena certificados `.cer`/`.key` (`e.firma`/CSD) en el repositorio ni realiza scraping o evasión de CAPTCHAs.

---

## Compilación, Pruebas y Uso Local

### 1. Compilar y ejecutar toda la suite de pruebas
```zsh
dotnet build SATPort.Mcp.slnx -c Release
dotnet test SATPort.Mcp.slnx -c Release --no-build
```

### 2. Probar visualmente sin LLM (MCP Inspector)
```zsh
SATPORT_ALLOWED_DIRECTORIES="$(pwd)/samples/cfdi-40-fixtures:$(pwd)/samples/cfdi-40-casos-auditoria" \
npx -y @modelcontextprotocol/inspector \
  dotnet "$(pwd)/src/SATPort.Mcp.Server.Stdio/bin/Release/net11.0/SATPort.Mcp.Server.Stdio.dll"
```

### 3. Registrar en un cliente MCP (`mcp_config.json`)
Autoriza únicamente tus carpetas de trabajo en `SATPORT_ALLOWED_DIRECTORIES` (separadas por `:` en macOS/Linux o `;` en Windows):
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

---

## Documentación Técnica Adicional
- [Manual Técnico completo](docs/MANUAL_TECNICO.md) — Arquitectura detallada, contratos de herramientas, seguridad LFPDPPP y límites de alcance.
- [Especificación Fiscal y Guía de Testeo](docs/ESPECIFICACION_FISCAL_Y_GUIA_TESTEO.md) — Matriz de pruebas contables y protocolo *Shadow Close*.
- [Dictamen de Confiabilidad Sprint 2](docs/DICTAMEN_CONFIABILIDAD_SPRINT2.md) — Evidencia de cobertura (`92.11%`), benchmark y pruebas JSON-RPC E2E.

> **Aviso:** `SATPort.Mcp` es una herramienta de auditoría técnica determinista y apoyo operativo. No sustituye el criterio legal ni el dictamen de un Contador Público Certificado ante el SAT.
