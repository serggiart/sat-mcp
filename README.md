# SATPort.Mcp (`sat-mcp`)

Local-first **Model Context Protocol (MCP)** server in **.NET 11 / C# 15** for deterministic **CFDI 4.0** technical auditing, local **Art. 69 / 69-B** CSV cross-checking, and official **SAT (Mexico)** status verification.

## Core Architecture (Clean Architecture)

- **`SATPort.Mcp.Domain`:** Immutable models using exact `decimal` arithmetic and official SAT catalogs (zero external dependencies).
- **`SATPort.Mcp.Application`:** Streaming CFDI 4.0 XML parser (including `implocal:ImpuestosLocales`) and audit, reconciliation, validation, batch status, and Art. 69/69-B cross-check use cases.
- **`SATPort.Mcp.Infrastructure`:** Safe `.xml`/`.zip`/`.csv` file access, directory boundary enforcement, resilient SOAP client with TTL caching + bounded concurrency, and optional HMAC-SHA256 pseudonymizer.
- **`SATPort.Mcp.Server.Stdio`:** MCP server over `stdio` (clean JSON-RPC 2.0 on `stdout`, logs on `stderr`).
- **`tests/`:** Unit and end-to-end integration tests using `xUnit`.

## Key Capabilities

- **MCP Tools:**
  - `auditar_carpeta_cfdi`: Batch `.xml`/`.zip` folder auditing with `implocal:ImpuestosLocales` totals.
  - `conciliar_ppd_complementos`: Deterministic `PPD` vs. `REP 2.0` payment reconciliation.
  - `validar_coherencia_fiscal`: Annex 20 fiscal coherence checks (single `.xml`, `.zip`, or directory, including `implocal`).
  - `verificar_estatus_sat`: Synchronous SAT SOAP status verification with TTL caching and concurrency control.
  - `verificar_estatus_sat_lote`: Batch SAT status verification across `.xml`/`.zip`/directory with deduplication, TTL cache, and `SemaphoreSlim` throttling.
  - `cruzar_listas_sat`: Local, offline cross-check of CFDI RFCs or explicit RFC lists against official SAT Art. 69-B (EFOS) and Art. 69 CSV files (UTF-8 and Latin-1).
- **Optional Privacy Mode (LFPDPPP 2025):** Set `SATPORT_PSEUDONYMIZE=true` (and optionally `SATPORT_PSEUDONYMIZATION_SALT`) to deterministically mask taxpayer RFCs, entity names, `expresionImpresa`, and error text at the MCP response boundary.
- **MCP Resources & Prompts:** Reference fiscal catalogs and guided monthly pre-close workflow.
- **Zero-Trust Local Security:** Strict directory allowlisting (`SATPORT_ALLOWED_DIRECTORIES`), anti-XXE and anti-Zip Bomb protections, with no stored `e.firma`/CSD certificates.

## Build & Test

```zsh
dotnet build SATPort.Mcp.slnx -c Release
dotnet test SATPort.Mcp.slnx -c Release --no-build
```

## Packaging & Distribution

### `dotnet tool` (`satport-mcp`)

```zsh
dotnet pack src/SATPort.Mcp.Server.Stdio/SATPort.Mcp.Server.Stdio.csproj -c Release -o ./artifacts/nupkg
dotnet tool install --global --add-source ./artifacts/nupkg SATPort.Mcp
```

### Self-Contained Binary (No .NET SDK Required)

```zsh
dotnet publish src/SATPort.Mcp.Server.Stdio/SATPort.Mcp.Server.Stdio.csproj -c Release -r osx-arm64 --self-contained true -o ./artifacts/publish/osx-arm64
```

*(Also supports `-r win-x64` and `-r linux-x64`.)*

## Basic MCP Client Configuration (`mcp_config.json`)

```json
{
  "mcpServers": {
    "satport-mcp": {
      "command": "satport-mcp",
      "env": {
        "SATPORT_ALLOWED_DIRECTORIES": "/PATH/TO/YOUR/CFDIS",
        "SATPORT_PSEUDONYMIZE": "false"
      }
    }
  }
}
```

> **Disclaimer:** Technical support tool for local pre-auditing; it does not replace a Certified Public Accountant or formal tax filings before SAT.
