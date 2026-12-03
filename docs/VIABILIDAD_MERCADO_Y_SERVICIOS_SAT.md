# Estudio de Servicios Web del SAT y Viabilidad Comercial — SATPort.Mcp (2026)

> **Alcance del documento:** Especificación técnica verificada empíricamente del Web Service `ConsultaCFDIService.svc`, mapa completo de servicios y recursos oficiales del SAT aprovechables (Community vs. Pro, con política estricta de **cero bypass de CAPTCHAs**), y análisis honesto de viabilidad comercial, competencia y precios en el mercado mexicano 2026.  
> **Proyecto:** `SATPort.Mcp` (`.NET 11` / `C# 15` / `ModelContextProtocol v2.4.0`, modelo Open-Core B2B).

---

## 1. Contrato Técnico Exacto de `ConsultaCFDIService.svc` (Verificado Empíricamente)

El Web Service público y síncrono del SAT para consultar la vigencia, cancelabilidad y estatus EFOS de un CFDI fue verificado directamente contra su WSDL (`?singleWsdl`) y su endpoint de producción mediante pruebas SOAP controladas.

### 1.1 Endpoint, Binding y Encabezados HTTP

| Parámetro | Valor Oficial Verificado |
| :--- | :--- |
| **URL Producción** | `https://consultaqr.facturaelectronica.sat.gob.mx/ConsultaCFDIService.svc` |
| **WSDL Completo** | `https://consultaqr.facturaelectronica.sat.gob.mx/ConsultaCFDIService.svc?singleWsdl` |
| **Binding / Protocolo** | `BasicHttpBinding_IConsultaCFDIService` — **SOAP 1.1** sobre HTTPS (`TransportBinding`, `RequireClientCertificate="false"`) |
| **Método HTTP** | `POST` |
| **Header `Content-Type`** | `text/xml; charset=utf-8` |
| **Header `SOAPAction`** | `"http://tempuri.org/IConsultaCFDIService/Consulta"` *(incluir comillas dobles en SOAP 1.1)* |
| **Autenticación** | Ninguna (servicio público oficial sin `e.firma`, sin API key y sin CAPTCHA) |

### 1.2 Estructura de Petición SOAP y Reglas de `expresionImpresa`

La operación `Consulta` (`targetNamespace="http://tempuri.org/"`) recibe un único parámetro `<expresionImpresa>` (`xs:string`, `nillable="true"`).

```xml
<?xml version="1.0" encoding="utf-8"?>
<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
  <s:Body>
    <Consulta xmlns="http://tempuri.org/">
      <expresionImpresa>?re=AAA010101AAA&amp;rr=XAXX010101000&amp;tt=116.00&amp;id=00000000-0000-0000-0000-000000000000</expresionImpresa>
    </Consulta>
  </s:Body>
</s:Envelope>
```

#### Reglas Críticas de Formateo y Escapado
1. **Parámetros obligatorios de la cadena lógica:**
   `?re={RFC_EMISOR}&rr={RFC_RECEPTOR}&tt={TOTAL}&id={UUID}`
   - **`re`** (RFC Emisor) y **`rr`** (RFC Receptor): normalizar con `Trim().ToUpperInvariant()`.
   - **`id`** (Folio Fiscal / UUID): formato estándar RFC 4122 (`8-4-4-4-12`), normalizado en mayúsculas y sin espacios.
   - **`fe`** (últimos 8 caracteres del `Sello` digital del emisor): presente en el QR oficial de CFDI 3.3/4.0, pero **opcional** para el Web Service SOAP. Se validó empíricamente contra producción que `?re=...&rr=...&tt=...&id=...` sin `fe` pasa la validación sintáctica sin arrojar `N - 601`.
2. **Formato de `tt` (Total del comprobante):**
   - El Anexo 20 define hasta 18 dígitos enteros y hasta 6 decimales (`decimal` con `CultureInfo.InvariantCulture`, **nunca** notación científica ni separadores de miles).
   - **Comprobantes con `Total = 0` (ej. CFDI tipo `P` / REP 2.0 y tipo `T` / Traslado):** se verificó empíricamente en vivo que tanto `tt=0` como `tt=0.00` son aceptados por el validador sintáctico del SAT (responden `602` en UUID inexistente y no `601`).
   - **Recomendación determinista:** formatear `decimal` en `CultureInfo.InvariantCulture` con `0.######` o preservando hasta 6 decimales sin ceros sobrantes a la derecha más allá de 2 decimales (ej. `6557.80` o `6557.8`, `0` → `"0"` o `"0.00"`).
3. **Escapado XML (`&amp;`) y RFCs con Ampersand (`&`):**
   - Dentro del documento SOAP, cada separador `&` entre parámetros **debe** viajar escapado como `&amp;` (o envuelto en `CDATA`). Si se construye el envelope con `System.Xml.Linq.XElement`, .NET realiza el escapado XML automáticamente y evita inyección XML.
   - **Caso borde de RFCs con `&`** (ej. `A&B010101AAA`, válido en personas morales mexicanas): en la cadena lógica *antes* de serializar XML, un `&` crudo dentro de `re` o `rr` rompería el parseo de parámetros del SAT; debe codificarse (`%26` pasó validación en vivo contra producción sin `601`; alternativamente `&amp;` doble-escapado según implementación WCF).

### 1.3 Estructura de Respuesta XML (`Acuse`) y Códigos Oficiales

#### Namespaces del WSDL Oficial
- Envelope SOAP: `http://schemas.xmlsoap.org/soap/envelope/`
- Operación (`ConsultaResponse` / `ConsultaResult`): `http://tempuri.org/`
- DataContract (`Acuse`): `http://schemas.datacontract.org/2004/07/Sat.Cfdi.Negocio.ConsultaCfdi.Servicio`
- XML Schema Instance (`i:nil="true"`): `http://www.w3.org/2001/XMLSchema-instance`

#### Respuesta Real Observada en Vivo (UUID inexistente de prueba)
```xml
<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
  <s:Body>
    <ConsultaResponse xmlns="http://tempuri.org/">
      <ConsultaResult xmlns:a="http://schemas.datacontract.org/2004/07/Sat.Cfdi.Negocio.ConsultaCfdi.Servicio"
                      xmlns:i="http://www.w3.org/2001/XMLSchema-instance">
        <a:CodigoEstatus>N - 602: Comprobante no encontrado.</a:CodigoEstatus>
        <a:EsCancelable/>
        <a:Estado>No Encontrado</a:Estado>
        <a:EstatusCancelacion/>
        <a:ValidacionEFOS/>
      </ConsultaResult>
    </ConsultaResponse>
  </s:Body>
</s:Envelope>
```

> **Nota crítica de implementación:** Los 5 nodos de `Acuse` tienen `minOccurs="0" nillable="true"` en el WSDL oficial. En producción pueden devolverse vacíos (`<a:EsCancelable/>`), con `i:nil="true"` o poblados. El parser debe usar `XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }` y normalizar nodos vacíos/`nil` a `null` o vacío consistente.

#### Catálogo de Valores de Respuesta

| Campo XML | Valores Conocidos | Significado Operativo y Fiscal |
| :--- | :--- | :--- |
| **`CodigoEstatus`** | `S - Comprobante obtenido satisfactoriamente.` | El CFDI existe en la base de datos del SAT y coincide con los parámetros enviados. |
| | `N - 601: La expresión impresa proporcionada no es válida.` | Error de formato en `expresionImpresa` (RFC, UUID, `tt` o `&` mal escapado). |
| | `N - 602: Comprobante no encontrado.` | El UUID no existe o alguno de los 4 datos (`re`, `rr`, `tt`, `id`) no coincide con el registro del SAT. |
| **`Estado`** | `Vigente` | El comprobante tiene efectos fiscales vigentes (sujeto a no estar en EFOS). |
| | `Cancelado` | El comprobante fue cancelado ante el SAT. **No deducible ni acreditable.** |
| | `No Encontrado` | No localizado en SAT (acompaña a `601` o `602`). |
| **`EsCancelable`** | `Cancelable sin aceptación` | Puede cancelarse unilateralmente sin requerir aprobación del receptor. |
| | `Cancelable con aceptación` | Requiere solicitud y aceptación del receptor vía Buzón Tributario (o 3 días hábiles de plazo vencido). |
| | `No cancelable` | Tiene documentos relacionados vigentes (ej. un REP 2.0 o nota de crédito ligada) que impiden cancelar directamente. |
| **`EstatusCancelacion`** | *(vacío / null)* | Sin proceso de cancelación activo o finalizado. |
| | `En proceso` | Solicitud de cancelación enviada; esperando respuesta del receptor (riesgo latente de deducción). |
| | `Cancelado sin aceptación` | Cancelado de forma directa. |
| | `Cancelado con aceptación` | Cancelado tras aceptación expresa del receptor. |
| | `Plazo vencido` | Cancelado automáticamente por afirmativa ficta (3 días hábiles sin respuesta). |
| | `Solicitud rechazada` | El receptor rechazó la cancelación; el CFDI sigue `Vigente`. |
| **`ValidacionEFOS`** | `200` *(o `201`)* | **Limpio:** el emisor (y terceros, en `201`) **no** aparece en el listado definitivo de EFOS (Art. 69-B CFF). |
| | `100` | **Alerta Crítica:** el RFC del **emisor** está en el listado de EFOS (Art. 69-B). |
| | `101` | **Alerta Crítica:** tanto el **emisor** como un **RFC a cuenta de terceros** están en el listado EFOS. |
| | `102` / `103` | **Alerta Alta:** el emisor no está listado, pero un **RFC a cuenta de terceros** sí está en EFOS. |
| | `104` | **Alerta Crítica:** el RFC del **emisor** figura en listado definitivo EFOS bajo supuesto específico de la autoridad. |
| | *(vacío / null)* | Comprobante no encontrado o validación no aplicable. |

### 1.4 Resiliencia y Límites Operativos de `ConsultaCFDIService.svc`
- El SAT **no publica un SLA formal** ni cabeceras `X-RateLimit-*`, pero presenta ventanas frecuentes de latencia alta (`> 5s`), cortes intermitentes (especialmente los días 15–17 de cada mes durante cierres fiscales) y bloqueos temporales por ráfagas agresivas desde una misma IP.
- **Diseño obligatorio:** `HttpClient` con `Microsoft.Extensions.Http.Resilience` (Polly): reintentos exponenciales con *jitter* solo ante fallos transitorios (`5xx`, timeout, `HttpRequestException`), *Circuit Breaker*, timeout acotado por intento (`10–15s`), concurrencia limitada al auditar lotes y caché local corta por `(UUID, Total)` con TTL configurable.

---

## 2. Mapa de Herramientas y Servicios Web Oficiales del SAT Aprovechables para `SATPort.Mcp`

Este inventario separa rigurosamente lo que cuenta con **canal oficial automatizable** de lo que está **restringido a PACs o bloqueado por CAPTCHA/login interactivo**. Por principio de ingeniería, cumplimiento normativo y ética técnica, **SATPort.Mcp adopta una política estricta de CERO bypass de CAPTCHAs y CERO scraping no autorizado** de portales del SAT.

### 2.1 Recursos y Servicios Oficiales Públicos (Sin `e.firma` — Base Edición Community)

1. **Consulta de Estatus de CFDI (`ConsultaCFDIService.svc`)**
   - **Canal:** SOAP 1.1 público (`https://consultaqr.facturaelectronica.sat.gob.mx/ConsultaCFDIService.svc`).
   - **Valor MCP:** Verifica en tiempo real si un XML local sigue `Vigente` o fue `Cancelado`, si tiene cancelación `En proceso` y su código `ValidacionEFOS`.
2. **Catálogos Oficiales y Esquemas XSD/XSLT del Anexo 20**
   - **Canales oficiales:**
     - Documentación y catálogos consolidados (`catCFDI.xls`): `https://www.sat.gob.mx/consultas/35025/formato-de-factura-electronica-(anexo-20)`
     - Esquema principal CFDI 4.0: `http://www.sat.gob.mx/sitio_internet/cfd/4/cfdv40.xsd`
     - Esquema de catálogos: `http://www.sat.gob.mx/sitio_internet/cfd/catalogos/catCFDI.xsd`
     - Esquemas de complementos oficiales (`Pagos20.xsd`, `nomina12.xsd`, `CartaPorte31.xsd`, `ComercioExterior20.xsd`) y hojas de transformación XSLT (`cadenaoriginal_4_0.xslt`, `cadenaoriginal_TFD_1_1.xslt`).
   - **Valor MCP:** Exposición de Resources actualizables (`sat://catalogos/*`), validación estructural determinista contra XSD oficial y regeneración local de cadena original.
3. **Listas Negras Oficiales Art. 69-B (EFOS) y Art. 69 (Incumplidos) en CSV — Datos Abiertos SAT**
   - **Canales oficiales:** Portal de Datos Abiertos del SAT (`https://www.sat.gob.mx/minisitio/DatosAbiertos/index.html` y vínculo directo histórico `http://omawww.sat.gob.mx/cifras_sat/Paginas/datos/vinculo.html?page=ListCompleta69B.html`).
   - **Archivos disponibles públicamente en CSV:**
     - **Art. 69-B (EFOS):** *Listado Completo*, *Presuntos*, *Definitivos*, *Desvirtuados* y *Sentencias Favorables*. Incluye RFC, Razón Social, estatus y fechas de publicación en SAT y DOF.
     - **Art. 69 (Incumplidos):** *No localizados*, *Créditos firmes*, *Créditos exigibles*, *Condonados*, *Cancelados* y *Sentencias condenatorias*.
   - **Valor MCP:** Cruce masivo **100% local en milisegundos** de miles de proveedores sin golpear SOAP uno por uno. Además, detecta **Presuntos** (que muchas veces `ValidacionEFOS` del SOAP aún reporta como `200` hasta que son definitivos) y **No localizados** (Art. 69), dando una alerta temprana superior al SOAP aislado.
4. **Repositorio Público de Certificados del SAT (`rdc.sat.gob.mx`)**
   - **Canal:** Descarga pública de certificados `.cer` (CSD y certificados de PAC) por número de serie (`NoCertificado` / `NoCertificadoSAT`).
   - **Valor MCP:** Permite verificar criptográficamente en local la firma digital (`Sello` y `SelloSAT`) de los XMLs con `System.Security.Cryptography.X509Certificates`, detectando XMLs alterados o apócrifos sin subir datos a terceros.
5. **APIs Públicas Oficiales Complementarias del Ecosistema Fiscal Mexicano**
   - **Banxico SIE API** (gratuita con token oficial): Tipo de Cambio FIX diario oficial (DOF) para validar conversiones de CFDIs en USD/moneda extranjera (Art. 20 CFF).
   - **INEGI API** (gratuita): INPC y UMA vigentes para cálculos exactos de recargos, actualizaciones y topes de deducción.

### 2.2 Servicios Oficiales Autenticados con `e.firma` (Base Edición Pro / SaaS B2B)

1. **Web Service Oficial de Descarga Masiva de CFDI v1.5 (Vigente 2025–2026)**
   - **Protocolo:** SOAP con firma digital **XMLDSig** (Canonicalización `C14N`, RSA-SHA1 + certificado `.cer` en Base64) utilizando la `e.firma` (FIEL) del contribuyente. **No acepta Contraseña (CIEC).**
   - **Flujo asíncrono en 4 endpoints oficiales (atención al cambio de dominio en el paso 4):**
     1. **Autenticación:** `https://cfdidescargamasivasolicitud.clouda.sat.gob.mx/Autenticacion/Autenticacion.svc` (`SOAPAction: http://DescargaMasivaTerceros.gob.mx/IAutenticacion/Autentica`) → devuelve token temporal usado en header `Authorization: WRAP access_token="..."`.
     2. **Solicitud:** `https://cfdidescargamasivasolicitud.clouda.sat.gob.mx/SolicitaDescargaService.svc` (`SOAPAction: http://DescargaMasivaTerceros.sat.gob.mx/ISolicitaDescargaService/SolicitaDescarga`) → devuelve `IdSolicitud`. *(Regla estricta v1.5: `FechaInicial < FechaFinal`.)*
     3. **Verificación:** `https://cfdidescargamasivasolicitud.clouda.sat.gob.mx/VerificaSolicitudDescargaService.svc` (`SOAPAction: http://DescargaMasivaTerceros.sat.gob.mx/IVerificaSolicitudDescargaService/VerificaSolicitudDescarga`) → devuelve `IdsPackages`.
     4. **Descarga de paquetes ZIP:** `https://cfdidescargamasiva.clouda.sat.gob.mx/DescargaMasivaService.svc` (`SOAPAction: http://DescargaMasivaTerceros.sat.gob.mx/IDescargaMasivaTercerosService/Descargar`).
   - **Límites operativos vigentes (v1.5):**
     - Máximo **200,000 CFDI (XML)** por solicitud o **1,000,000 de registros** en modo *Metadata*.
     - Antigüedad máxima: **5 ejercicios fiscales anteriores más el ejercicio en curso** (6 años en total).
     - Vigencia de paquetes listos en servidores SAT: **72 horas** antes de expirar.
   - **Valor MCP Pro:** Elimina por completo la descarga manual de ZIPs; permite sincronización programada multi-RFC y conciliación continua automática.

### 2.3 Recursos SIN API Oficial Pública (Restringidos a PAC o Bloqueados por CAPTCHA — Cero Bypass)

| Recurso SAT | Estado Real en 2026 | ¿Tiene API Oficial Pública? | Postura y Alternativa Legal para `SATPort.Mcp` |
| :--- | :--- | :--- | :--- |
| **LCO (Lista de Contribuyentes Obligados)** | Padrón diario XML firmado/comprimido que indica RFCs con CSD activo/revocado. | **No pública.** Distribución oficial restringida a **PACs autorizados**. | No intentar extracción no autorizada. Para clientes Enterprise que requieran validación LCO en vivo, ofrecer integración opcional vía **PAC aliado autorizado** (ej. SW Sapien / Finkok) con API key del propio cliente. |
| **Validador de RFC del SAT (Individual y Masivo 5,000 RFCs)** | Formulario web en portal del SAT protegido por **CAPTCHA** gráfico. | **No.** | **Prohibido bypass/OCR de CAPTCHA.** En Community: validación local determinista de sintaxis (12/13 caracteres), fecha válida y algoritmo oficial de dígito verificador. Para estatus activo ante el padrón, consumir vía PAC/aliado legal o carga manual del usuario. |
| **Constancia de Situación Fiscal (CSF) y Opinión 32-D** | Descargable solo en portal autenticado (Contraseña/`e.firma` + CAPTCHA) o app SAT ID. | **No.** | **Prohibido scraping/bypass.** Alternativa de altísimo valor y 100% legal: tool local que lea el **PDF oficial de la CSF** entregado por el cliente/proveedor y extraiga `RFC`, `Razón Social`, `Código Postal` y `Regímenes Fiscales` para auditar automáticamente que sus CFDIs 4.0 coincidan letra por letra. |
| **Buzón Tributario y Declaraciones Mensuales Prellenadas** | Portal web interactivo autenticado (`e.firma`/Contraseña + CAPTCHA). | **No.** | **Prohibido scraping/bypass.** En Pro: aceptar exportación oficial en PDF/CSV de declaraciones o acuses proporcionados por el contador para conciliar automáticamente el IVA/ISR declarado contra los XMLs auditados. |

### 2.4 Matriz Resumen de Arquitectura SAT → Edición de Producto

| Servicio / Recurso SAT | Protocolo / Formato | Autenticación | Edición Recomendada | Prioridad en Roadmap |
| :--- | :--- | :--- | :--- | :--- |
| `ConsultaCFDIService.svc` | SOAP 1.1 síncrono | Pública | **Community** | Sprint 2 (Actual) |
| Catálogos y XSD/XSLT Anexo 20 | XLS / XSD / XSLT estáticos | Pública | **Community** | Sprint 2–3 |
| Listas Art. 69-B (EFOS) y Art. 69 | CSV público (Datos Abiertos) | Pública | **Community** *(cruce local)* / **Pro** *(alertas continuas multi-RFC)* | Sprint 3 (Community) / Sprint 4 (Pro) |
| Certificados CSD/PAC (`rdc.sat.gob.mx`) | HTTP descarga `.cer` | Pública | **Community** *(opcional Sprint 3+)* | Sprint 3–4 |
| APIs Banxico (FIX) / INEGI (UMA, INPC) | REST JSON oficial | Token gratuito | **Community / Pro** | Sprint 4 |
| Descarga Masiva CFDI v1.5 | SOAP + XMLDSig + WRAP | `e.firma` (`.cer`/`.key`) | **Pro** *(SaaS y Docker BYOC)* | Sprint 4 |
| LCO / Validador RFC activo | Vía PAC autorizado | API Key PAC | **Pro / Enterprise** *(conector BYOK)* | Post-Sprint 4 |
| Parseo local PDF de CSF / Opinión 32-D | Archivo local del usuario | Ninguna (offline) | **Community / Pro** | Sprint 3–4 |

---

## 3. Validación de Viabilidad Comercial en el Mercado Mexicano Actual (2026)

### 3.1 Mapa Competitivo Real en México (2026)

El mercado mexicano de software fiscal no es un campo vacío; está fuertemente consolidado en tres capas, **incluyendo ya competidores tempranos basados en MCP** que deben tomarse en serio:

| Competidor | Categoría | Precios de Referencia en México (2026, MXN) | Fortaleza Principal | Debilidad / Brecha frente a `SATPort.Mcp` |
| :--- | :--- | :--- | :--- | :--- |
| **CONTPAQi** (*Contabilidad*, *XML en Línea+*, *Analiza*, *Decide*) | Incumbente dominante (despachos y PyMEs) | Contabilidad Multi-RFC: `$6,190/año + IVA`<br>XML en Línea+: `$1,790/año + IVA`<br>Analiza: `$4,190–$16,990/año + IVA` (1 a 20 RFCs)<br>Decide: `$2,990–$14,390/año + IVA` | Estándar de facto en México, red masiva de distribuidores, pólizas contables completas. | Ecosistema Windows legado, silos rígidos, cero interoperabilidad nativa con agentes IA modernos (MCP), licenciamiento fragmentado por módulo y usuario. |
| **ezaudita** | Auditoría fiscal cloud para despachos | PyME (1 RFC): `$4,290/año`<br>Empresarial (3 RFCs): `$5,990/año`<br>Corporativo (10 RFCs): `$10,390/año`<br>Despachos (RFCs ilimitados, 5 usr): `$15,690/año` *(IVA incl.)* | Especialista reconocido en auditoría SAT, cruces con ADD CONTPAQi (`+$3,990/año`), EFOS y tablero fiscal. | Interfaz tradicional por pantallas y exportaciones a Excel; no opera como motor conversacional/programático para agentes IA ni es local Zero-Trust. |
| **AdminXML / MiAdminXML** | Utilidad desktop de descarga y reportes XML | Básica: `$0` (límite diario)<br>Plus: `$1,449/año`<br>Pro (WebService 200k): `$2,295/año` *(IVA incl.)* | Muy barato, popular entre contadores independientes en Windows, descarga directa SAT. | Herramienta desktop monopuesto de escritorio antiguo; sin automatización multi-agente, sin API/MCP ni auditoría conversacional. |
| **Box Factura** | Bóveda fiscal cloud + IA + API | Gratis: `$0` (limitado)<br>Básico (3 empresas): `$99/mes`<br>Premium (ilimitadas, 3 usr + IA + DIOT): `$399/mes` (`~$3,990/año`) | Precio agresivo, ya ofrece asistente IA integrado, generación de DIOT y API REST. | Modelo 100% cloud-custodial (requiere subir credenciales/XMLs a servidores de terceros); no ofrece motor MCP local Zero-Trust ni despliegue self-hosted. |
| **Syntage (antes SAT.ws)** | Infraestructura Open Data / API Fiscal B2B | Tier 1 (25 RFCs): `~$6,000/mes + IVA`<br>Tier 2 (75 RFCs): `~$12,000/mes`<br>Tier 4 (200 RFCs): `~$22,000/mes` | API madura para fintechs, KYB y evaluación crediticia masiva. | Precio inaccesible para PyMEs y despachos contables pequeños/medianos; orientado a riesgo crediticio, no a cierre mensual contable. |
| **SW Sapien / Facturama** | PACs y plataformas de timbrado API | Facturama módulo masivo/API: `~$1,650/año` (+ timbres)<br>SW Sapien: por volumen de timbres/ERP | Alta disponibilidad en timbrado (70–100 ms) e integración con ERPs. | Su core es emisión/timbrado, no auditoría determinista ni conciliación profunda PPD vs. REP 2.0. |
| **Fiscalia** | Portal normativo y herramientas de consulta | Membresía anual bajo cotización | Autoridad editorial en criterios fiscales y reformas. | Plataforma de consulta/referencia, no motor automatizado de auditoría masiva de XMLs. |
| **Servidores MCP emergentes MX** (`itzamna-mx/mcp-sat`, `mx-fiscal-mcp-server`, `herramientas-fiscales-mcp`, `mcp-cfdi-mx`, `Tlaloc MCP`) | Competencia directa en protocolo MCP (2025–2026) | OSS gratuitos (`uvx`/`npx`) y `Tlaloc MCP` comercial por consumo | Primeros en llegar a GitHub/MCP; `itzamna-mx/mcp-sat` ya cubre `ConsultaCFDIService` + Art. 69-B SQLite; `herramientas-fiscales-mcp` cubre cálculos DOF (UMA/INPC). | Casi todos son scripts ligeros en Python/Node orientados a consultas unitarias (1 CFDI / 1 RFC). **Ninguno** combina hoy motor batch compilado de alto rendimiento (`~220 ms` / 1,000 XMLs + ZIP), conciliación profunda PPD vs. REP 2.0 en `decimal` exacto, guardrails enterprise (anti-XXE, Path Traversal, LFPDPPP) y ruta `Streamable HTTP` + Descarga Masiva v1.5. |

### 3.2 Ventajas Diferenciadoras Reales de `SATPort.Mcp` (.NET 11 + IA Determinista)

1. **Separación Estricta entre Razonamiento (LLM) y Aritmética Fiscal (.NET `decimal`):** los contadores rechazan chatbots que "suman facturas" porque las alucinaciones generan multas del SAT. En `SATPort.Mcp`, el LLM **nunca suma centavos ni interpreta XML crudo**: invoca motores compilados en C# con aritmética `decimal` exacta, devolviendo evidencia auditable por UUID.
2. **Rendimiento Nativo en Lotes Masivos:** procesar 1,000 XMLs/ZIPs en **~220 ms** (verificado en Sprint 1) permite auditar cierres mensuales completos de decenas de empresas en segundos, algo donde servidores MCP interpretados (Python/Node) o herramientas que inyectan XMLs al contexto del LLM fallan por costo de tokens y latencia.
3. **Conciliación Profunda PPD vs. REP 2.0:** el dolor fiscal #1 en México en 2025–2026 (causa directa de cartas invitación y rechazo de IVA acreditable) no es saber si una factura existe, sino **conciliar saldos insolutos de facturas `PPD` contra parcialidades `pago20:DoctoRelacionado`**. Ningún MCP abierto actual en México resuelve esto con rigor contable completo.
4. **Arquitectura Enterprise y Privacidad Zero-Trust Local (LFPDPPP 2025):** la edición Community corre 100% en la máquina del contador (ningún RFC, nómina ni monto sale a servidores intermedios) y la Clean Architecture permite desplegar la edición Pro tanto en SaaS como en contenedor **Docker auto-hospedado (BYOC)** dentro de la infraestructura del despacho o corporativo.
5. **Seguridad Auditada por Diseño:** anti-XXE estricto, `AllowedDirectoryGuard` anti-Path Traversal/symlinks, límites contra Zip Bombs, `stdout` puro para JSON-RPC y resiliencia Polly contra la intermitencia del SAT.

### 3.3 Evaluación Honesta de Riesgos de Adopción en México

Un análisis realista debe señalar los **5 riesgos críticos** que podrían frenar la adopción comercial si no se mitigan desde el diseño del producto:

1. **Brecha de Usabilidad en el Contador Tradicional (Riesgo Alto):**
   - El 85%+ de los contadores en México trabaja en Windows + Excel + CONTPAQi. **No van a instalar `.NET SDK`, compilar código ni editar `mcp_config.json`.**
   - *Mitigación:* Community (`dotnet tool`) atrae a desarrolladores, integradores ERP y contadores tech (evangelizadores). Para vender Pro a despachos contables, el onboarding debe ser **cero código**: conector remoto `Streamable HTTP` con OAuth (1 clic desde Claude / ChatGPT / Copilot / Antigravity) o un instalador nativo firmado para Windows/macOS.
2. **Confianza Fiscal y Responsabilidad Profesional (Riesgo Alto):**
   - El contador responde con su reputación y el cliente con la restricción temporal de su CSD (Art. 17-H Bis CFF). Nadie confiará en una caja negra de IA.
   - *Mitigación:* cada resultado debe incluir trazabilidad completa (UUID, archivo fuente, regla Anexo 20 aplicada, desglose exacto) y opción de exportar el papel de trabajo a Excel/CSV verificable. Mantener siempre el descargo de que es una herramienta de auditoría técnica, no dictamen legal de CPC.
3. **Nueva LFPDPPP (marzo 2025) y Temor a Custodia de `e.firma` (Riesgo Crítico en Pro):**
   - El **20 de marzo de 2025** se publicó en el DOF la **nueva LFPDPPP** (vigente desde el 21 de marzo de 2025), tras la extinción del INAI. La vigilancia y sanción recae ahora en la **Secretaría Anticorrupción y Buen Gobierno (SABG)**, con multas en UMA que pueden superar **320,000 UMA** (y duplicarse en datos sensibles), además de exigencias estrictas de consentimiento, plazo de conservación y supresión segura.
   - Además, los despachos mexicanos desconfían profundamente de subir archivos `.cer`/`.key` y contraseñas de `e.firma` a la nube de un proveedor joven (riesgo de mal uso fiscal o filtración).
   - *Mitigación:* (a) Aviso de privacidad actualizado a la LFPDPPP 2025 y SABG + contrato de encargado de tratamiento; (b) cifrado por tenant con KMS/HSM y borrado verificable; (c) ofrecer **Agente Local de Descarga / Docker Self-Hosted (BYOC)** en planes Despacho/Enterprise para que la `e.firma` **nunca abandone la red del cliente**.
4. **Intermitencia y Cambios Unilaterales del SAT (Riesgo Medio-Alto):**
   - El SAT modifica contratos sin largos periodos de gracia (ej. migración obligatoria a Descarga Masiva v1.5 en 2025) y sufre saturación en cierres mensuales.
   - *Mitigación:* Polly (retries + Circuit Breaker), cola de trabajos asíncrona en Pro, caché local inteligente y pruebas de humo continuas contra los WSDL oficiales.
5. **Compresión de Precios en el Segmento PyME (Riesgo Medio):**
   - Con **Box Factura a `$399 MXN/mes`** y **AdminXML a `$1,449–$2,295 MXN/año`**, intentar cobrar `$2,000 MXN/mes` por un solo RFC solo por descargar y listar XMLs es comercialmente inviable.
   - *Mitigación:* posicionar `SATPort.Mcp Pro` en el segmento de **mayor retorno por hora-contador**: despachos multi-RFC (10–100+ clientes), auditoría pre-declaración, conciliación PPD/REP automatizada, monitoreo Art. 69/69-B e integración de agentes IA en flujos corporativos/ERP.

### 3.4 Recomendación Honesta de Modelo Open-Core y Estrategia de Precios (MXN 2026)

#### Ajuste Estratégico a la Frontera Community vs. Pro
En el Plan Maestro inicial, las listas negras Art. 69-B figuraban exclusivamente en Pro. **Recomendación comercial basada en el mercado 2026:** dado que `itzamna-mx/mcp-sat` y `herramientas-fiscales-mcp` ya ofrecen consulta local de Art. 69-B gratis en GitHub, **conviene incluir la consulta local puntual del CSV oficial Art. 69-B en Community** (para eliminar cualquier objeción de adopción frente a competidores OSS) y reservar para **Pro** lo que realmente genera valor recurrente B2B y costo operativo:
- **Community (Open Source — Gratis, licencia MIT o Apache-2.0):**
  - Transporte local `stdio`, 100% offline/Zero-Trust.
  - Auditoría masiva de carpetas `.xml`/`.zip` (`auditar_carpeta_cfdi`), conciliación `PPD` vs. `REP 2.0`, validación de coherencia fiscal Anexo 20, `verificar_estatus_sat` (SOAP), catálogos oficiales SAT, prompt `cierre-mensual-iva` y cruce local bajo demanda contra CSV Art. 69-B.
  - Distribución: GitHub + `dotnet tool install -g SATPort.Mcp` (y binarios *self-contained* para usuarios sin .NET SDK).
- **Pro (Licencia Comercial / SaaS B2B y Self-Hosted Docker):**
  - Transporte remoto `Streamable HTTP` (ASP.NET Core) con OAuth 2.1 / API Keys y multi-usuario con roles.
  - **Descarga Masiva SAT v1.5 automatizada y programada** con bóveda cifrada de `e.firma` (o runner local / Docker BYOC para que la FIEL no salga del despacho).
  - **Monitoreo continuo y alertas automáticas** de cambios de estatus (facturas canceladas retroactivamente) y listas Art. 69 / 69-B sobre toda la cartera de proveedores.
  - **Auditoría histórica multi-RFC**, exportación directa de papeles de trabajo (Excel / precarga DIOT / comparativo IVA acreditable vs. trasladado) y conectores opcionales a PACs / ERPs (CONTPAQi ADD, Odoo, SAP).

#### Estructura de Precios Realistas en México (2026, MXN antes de IVA)

| Plan | Precio Mensual | Precio Anual (~2 meses gratis) | Capacidad y Alcance | Posicionamiento Competitivo |
| :--- | :--- | :--- | :--- | :--- |
| **Community** *(Open Source)* | **$0 MXN** | **$0 MXN** | Local `stdio`, sin límite de XMLs locales, sin `e.firma`, uso individual/dev. | Motor de adquisición y reputación técnica; supera en rendimiento y conciliación PPD a los MCP OSS actuales. |
| **Pro PyME / Independiente** | **$490 MXN/mes** | **$4,900 MXN/año** | Hasta **3 RFCs**, 2 usuarios, `Streamable HTTP`, Descarga Masiva v1.5 automática, alertas Art. 69/69-B, exportación Excel. | Compite directamente contra **CONTPAQi Analiza** (`$4,190–$5,790/año`) y **ezaudita PyME/Empresarial** (`$4,290–$5,990/año`), sumando flujo IA nativo. |
| **Pro Despacho** *(Sweet Spot Comercial)* | **$1,490 MXN/mes** | **$14,900 MXN/año** | Hasta **35 RFCs**, 5 usuarios, cierres mensuales programados, alertas retroactivas de cancelación y EFOS, soporte prioritario. *(RFC adicional: `$35 MXN/mes`; usuario adicional: `$190 MXN/mes`.)* | Por debajo o a la par de **ezaudita Despachos** (`$15,690/año`) y **CONTPAQi Analiza Corporativo** (`$16,990/año` para 20 RFCs), con enorme ahorro en horas de conciliación PPD/REP. |
| **Enterprise / Self-Hosted (Docker BYOC)** | **Desde $4,900 MXN/mes** | **Desde $49,000 MXN/año** | **100+ RFCs** (o ilimitados en infraestructura del cliente), despliegue Docker *on-premise* (custodia 100% interna de `e.firma`), OAuth 2.1/SSO, conector PAC (LCO), SLA. | Alternativa muy competitiva frente a **Syntage** (`$6,000–$22,000/mes`) y corporativos que prohíben por LFPDPPP subir XMLs/FIEL a nubes de terceros. |

### 3.5 Veredicto Honesto de Viabilidad Comercial

- **Dictamen:** **VIABLE CON ENFOQUE DISCIPLINADO (B2B Open-Core de Nicho Alto Valor).**
- **Dónde SÍ hay negocio sólido en 2026:** Despachos contables modernos (15 a 100+ clientes), áreas de contraloría/fiscal de PyMEs medianas y equipos de ingeniería/consultoría que ya usan Claude, ChatGPT, Copilot o agentes propios y necesitan **auditoría CFDI determinista, conciliación PPD/REP masiva y cumplimiento LFPDPPP sin alucinaciones**.
- **Dónde NO hay negocio (trampa a evitar):** Intentar cobrar por "descarga básica de XMLs" (mercado comoditizado por AdminXML a `$1,449/año` y Box Factura a `$99–$399/mes`) o esperar que contadores tradicionales adopten una herramienta que exija consola/JSON manual.
- **Condición de éxito para los próximos 90 días (Sprints 3–4):**
  1. Cerrar Sprint 2 con **precisión fiscal verificada ≥ 85–90%** y cero errores en conciliación PPD/REP + SOAP SAT.
  2. Publicar Community en GitHub + NuGet (`dotnet tool`) + binarios listos para macOS/Windows y captar los primeros **5 despachos piloto reales** validando el ahorro de tiempo en el cierre mensual de IVA.
  3. Construir la edición Pro priorizando **Descarga Masiva v1.5 + opción Docker Self-Hosted (cero custodia externa de `e.firma`) + exportación de papel de trabajo a Excel**, antes de dispersarse en complementos secundarios.
