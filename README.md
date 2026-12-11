# SATPort.Mcp (`sat-mcp`)

Local-first **Model Context Protocol (MCP)** server in **.NET 11 / C# 15** for deterministic **CFDI 4.0** technical auditing and official **SAT (Mexico)** status verification.

## Core Architecture (Clean Architecture)

- **`SATPort.Mcp.Domain`:** Immutable models using exact `decimal` arithmetic and official SAT catalogs (zero external dependencies).
- **`SATPort.Mcp.Application`:** Streaming CFDI 4.0 XML parser and audit, reconciliation, and validation use cases.
- **`SATPort.Mcp.Infrastructure`:** Safe `.xml`/`.zip` file access, directory boundary enforcement, and resilient SOAP client.
- **`SATPort.Mcp.Server.Stdio`:** MCP server over `stdio` (clean JSON-RPC 2.0 on `stdout`, logs on `stderr`).
- **`tests/`:** Unit and end-to-end integration tests using `xUnit`.

## Key Capabilities

- **MCP Tools:** Batch `.xml`/`.zip` folder auditing, `PPD` vs. `REP 2.0` payment reconciliation, Annex 20 fiscal coherence checks, and SAT status verification.
- **MCP Resources & Prompts:** Reference fiscal catalogs and guided monthly pre-close workflow.
- **Zero-Trust Local Security:** Strict directory allowlisting (`SATPORT_ALLOWED_DIRECTORIES`), anti-XXE and anti-Zip Bomb protections, with no stored `e.firma`/CSD certificates.

## Build & Test

```zsh
dotnet build SATPort.Mcp.slnx -c Release
dotnet test SATPort.Mcp.slnx -c Release --no-build
```

## Basic MCP Client Configuration (`mcp_config.json`)

```json
{
  "mcpServers": {
    "satport-mcp": {
      "command": "/usr/local/share/dotnet/dotnet",
      "args": [
        "/PATH/TO/sat-mcp/src/SATPort.Mcp.Server.Stdio/bin/Release/net11.0/SATPort.Mcp.Server.Stdio.dll"
      ],
      "env": {
        "SATPORT_ALLOWED_DIRECTORIES": "/PATH/TO/YOUR/CFDIS"
      }
    }
  }
}
```

> **Disclaimer:** Technical support tool for local pre-auditing; it does not replace a Certified Public Accountant or formal tax filings before SAT.
