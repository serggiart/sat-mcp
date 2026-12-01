# SATPort.Mcp (`sat-mcp`)

Servidor **Model Context Protocol (MCP)** de auditoría fiscal **CFDI 4.0 (Anexo 20)** y conciliación ante el **SAT (México)** construido en **.NET 11.0 / C# 15** con `ModelContextProtocol v2.4.0`.

## Estado Actual — Sprint 1 Completado
- Solución Clean Architecture (`SATPort.Mcp.slnx`): `Domain`, `Application`, `Infrastructure`, `Server.Stdio`, `UnitTests`.
- Modelo inmutable `CfdiComprobante` con aritmética exclusivamente `decimal`.
- Parser seguro CFDI 4.0 (`XmlReader` con `DtdProcessing.Prohibit` + `XmlResolver = null`) con soporte para `.xml` y `.zip`, Ingreso (`I`), Egreso (`E`), Pago REP 2.0 (`P`), Nómina 1.2 (`N`) y Traslado (`T`).
- Guardrail anti-Path Traversal basado en lista blanca (`AllowedDirectories`).
- Servidor MCP `stdio` con logging estricto hacia `stderr` y herramienta `auditar_carpeta_cfdi`.
- Suite `xUnit` (14 pruebas) incluyendo benchmark de **1,000 XMLs procesados en ~220 ms** (`< 1.5s`).

## Documentación
Consulta el [Manual Técnico completo](docs/MANUAL_TECNICO.md) para arquitectura detallada, capacidades, seguridad LFPDPPP, limitaciones y guía de uso en Antigravity.

## Inicio Rápido
```bash
dotnet build SATPort.Mcp.slnx -c Release
dotnet test SATPort.Mcp.slnx -c Release --no-build
```
