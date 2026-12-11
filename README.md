# SATPort.Mcp (`sat-mcp`)

Servidor **Model Context Protocol (MCP)** local-first en **.NET 11 / C# 15** para auditoría técnica determinista de comprobantes **CFDI 4.0** y consultas de estatus ante el **SAT (México)**.

## Arquitectura Esencial (Clean Architecture)

- **`SATPort.Mcp.Domain`:** Modelos inmutables en aritmética `decimal` exacta y catálogos SAT (cero dependencias externas).
- **`SATPort.Mcp.Application`:** Parser *streaming* CFDI 4.0 y casos de uso de auditoría, conciliación y validación.
- **`SATPort.Mcp.Infrastructure`:** Lectura segura de `.xml`/`.zip`, control de directorios permitidos y cliente SOAP resiliente.
- **`SATPort.Mcp.Server.Stdio`:** Servidor MCP sobre `stdio` (JSON-RPC 2.0 puro en `stdout`, logs en `stderr`).
- **`tests/`:** Pruebas unitarias y de integración E2E en `xUnit`.

## Capacidades Principales

- **Herramientas MCP:** auditoría masiva de carpetas `.xml`/`.zip`, conciliación `PPD` vs. complementos de pago `REP 2.0`, validación de coherencia fiscal Anexo 20 y verificación de estatus ante el SAT.
- **Recursos y Prompts MCP:** exposición de catálogos fiscales de referencia y flujo guiado para pre-cierre mensual.
- **Seguridad Local Zero-Trust:** aislamiento estricto por directorio (`SATPORT_ALLOWED_DIRECTORIES`), protección anti-XXE y anti-Zip Bomb, sin almacenar certificados `e.firma`/CSD.

## Compilación y Pruebas

```zsh
dotnet build SATPort.Mcp.slnx -c Release
dotnet test SATPort.Mcp.slnx -c Release --no-build
```

## Registro Básico en Cliente MCP (`mcp_config.json`)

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

> **Aviso:** Herramienta técnica de apoyo para pre-auditoría local; no sustituye el criterio ni el dictamen de un Contador Público Certificado.
