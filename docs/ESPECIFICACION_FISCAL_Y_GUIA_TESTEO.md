# Especificación Fiscal CFDI 4.0 (Anexo 20) y Guía de Testeo Contable — `SATPort.Mcp`

> **Rol Emisor:** Contaduría Pública y Fiscalista (México — SAT / CFF / LIVA / LISR / RMF / Anexo 20 CFDI 4.0)  
> **Alcance:** Especificación normativa determinista para Sprint 2 (`Domain`, `Application`, `Resources`, `Prompts`) y Protocolo de Validación Realista para Contadores Públicos, Despachos y PyMEs en México.  
> **Principio Rector:** Toda aritmética fiscal se ejecuta exclusivamente en tipo `decimal` exacto (cero punto flotante) y bajo separación estricta entre cálculo determinista (C#) y análisis conversacional (LLM).

---

## Parte I — Especificación Fiscal Exacta para Sprint 2 (SAT / Anexo 20 CFDI 4.0)

### 1. Catálogo Oficial de Regímenes Fiscales (`c_RegimenFiscal`) — Resource `sat://catalogos/regimenes-fiscales`

En CFDI 4.0, el atributo `RegimenFiscal` del Emisor y `RegimenFiscalReceptor` del Receptor deben corresponder exactamente al catálogo oficial `c_RegimenFiscal` publicado por el SAT y coincidir con la Constancia de Situación Fiscal vigente. Las **19 claves vigentes** son:

| Clave | Descripción Oficial SAT (`c_RegimenFiscal`) | Persona Física | Persona Moral | Notas Fiscales y de Validación |
| :---: | :--- | :---: | :---: | :--- |
| `601` | General de Ley Personas Morales | No | Sí | Régimen ordinario Título II LISR (RFC 12 caracteres). |
| `603` | Personas Morales con Fines no Lucrativos | No | Sí | Título III LISR (donatarias, asociaciones civiles, sindicatos). |
| `605` | Sueldos y Salarios e Ingresos Asimilados a Salarios | Sí | No | Único régimen autorizado para `UsoCFDI = CN01` (Nómina). No admite `G01`/`G03`/`I01–I08`. |
| `606` | Arrendamiento | Sí | No | Admite gastos operativos (`G01–G03`, `I01–I08`) y deducciones personales (`D01–D10`). |
| `607` | Régimen de Enajenación o Adquisición de Bienes | Sí | No | Solo admite deducciones personales (`D01–D10`), `S01` y `CP01`. |
| `608` | Demás ingresos | Sí | No | Solo admite deducciones personales (`D01–D10`), `S01` y `CP01`. |
| `610` | Residentes en el Extranjero sin Establecimiento Permanente en México | Sí | Sí | Solo admite `S01` y `CP01`. Usualmente ligado a `XEXX010101000` si no tienen RFC mexicano. |
| `611` | Ingresos por Dividendos (socios y accionistas) | Sí | No | Solo admite deducciones personales (`D01–D10`), `S01` y `CP01`. |
| `612` | Personas Físicas con Actividades Empresariales y Profesionales | Sí | No | Honorarios y actividad empresarial (sujeto a retención 10% ISR + 2/3 IVA al facturar honorarios a PM). Admite `G`, `I`, `D`, `S01`, `CP01`. |
| `614` | Ingresos por intereses | Sí | No | Solo admite deducciones personales (`D01–D10`), `S01` y `CP01`. |
| `615` | Régimen de los ingresos por obtención de premios | Sí | No | Solo admite deducciones personales (`D01–D10`), `S01` y `CP01`. |
| `616` | Sin obligaciones fiscales | Sí | No | Obligatorio para facturas al público en general (`XAXX010101000`). Solo admite `S01`, `CP01` y `G02` (devoluciones/descuentos). |
| `620` | Sociedades Cooperativas de Producción que optan por diferir sus ingresos | No | Sí | Persona Moral con estímulo de diferimiento. |
| `621` | Incorporación Fiscal | Sí | No | Régimen en transición (RIF). Admite `G01–G03`, `I01–I08`, `S01`, `CP01`. **No admite `D01–D10`**. |
| `622` | Actividades Agrícolas, Ganaderas, Silvícolas y Pesqueras | No | Sí | Sector primario (AGAPES Personas Morales en CFDI 4.0). |
| `623` | Opcional para Grupos de Sociedades | No | Sí | Integración fiscal de grupos empresariales. |
| `624` | Coordinados | No | Sí | Autotransporte terrestre de carga o pasajeros (PM). |
| `625` | Régimen de las Actividades Empresariales con ingresos a través de Plataformas Tecnológicas | Sí | No | Admite `G01–G03`, `I01–I08`, `D01–D10`, `S01` y `CP01`. |
| `626` | Régimen Simplificado de Confianza | Sí | Sí | **RESICO** (Física y Moral). PF sujeta a retención **1.25% ISR** al facturar a PM (Art. 113-J LISR). **NO admite deducciones personales `D01–D10`** en catálogo SAT. |

> **Validación complementaria de Tipo de Persona por longitud de RFC:**
> - **Persona Moral:** RFC de **12 caracteres** (3 letras + 6 dígitos fecha + 3 homoclave). Debe usar un régimen con `Persona Moral = Sí`.
> - **Persona Física:** RFC de **13 caracteres** (4 letras + 6 dígitos fecha + 3 homoclave). Debe usar un régimen con `Persona Física = Sí`.
> - **Excepción genéricos SAT:** `XAXX010101000` (Público en General, 13 chars → `616`, `UsoCFDI = S01`) y `XEXX010101000` (Extranjero, 13 chars → `616` o `610`, `UsoCFDI = S01`).

---

### 2. Matriz Oficial de Combinaciones `c_UsoCFDI` ↔ `RegimenFiscalReceptor` (Anexo 20 — Regla `CFDI40161`)

Toda combinación fuera de esta matriz provoca el rechazo oficial del SAT/PAC (**Error `CFDI40161`**) o evidencia una inconsistencia fiscal grave en comprobantes recibidos.

#### 2.1 Catálogo `c_UsoCFDI` (24 claves vigentes) y Regímenes Permitidos

| Clave `UsoCFDI` | Descripción Oficial SAT (`c_UsoCFDI`) | Física | Moral | Regímenes Fiscales del Receptor Permitidos (`c_RegimenFiscal`) |
| :---: | :--- | :---: | :---: | :--- |
| `G01` | Adquisición de mercancías | Sí | Sí | `601, 603, 606, 612, 620, 621, 622, 623, 624, 625, 626` |
| `G02` | Devoluciones, descuentos o bonificaciones | Sí | Sí | `601, 603, 606, 612, 616, 620, 621, 622, 623, 624, 625, 626` *(incluye `616`)* |
| `G03` | Gastos en general | Sí | Sí | `601, 603, 606, 612, 620, 621, 622, 623, 624, 625, 626` |
| `I01` | Construcciones | Sí | Sí | `601, 603, 606, 612, 620, 621, 622, 623, 624, 625, 626` |
| `I02` | Mobiliario y equipo de oficina por inversiones | Sí | Sí | `601, 603, 606, 612, 620, 621, 622, 623, 624, 625, 626` |
| `I03` | Equipo de transporte | Sí | Sí | `601, 603, 606, 612, 620, 621, 622, 623, 624, 625, 626` |
| `I04` | Equipo de cómputo y accesorios | Sí | Sí | `601, 603, 606, 612, 620, 621, 622, 623, 624, 625, 626` |
| `I05` | Dados, troqueles, moldes, matrices y herramental | Sí | Sí | `601, 603, 606, 612, 620, 621, 622, 623, 624, 625, 626` |
| `I06` | Comunicaciones telefónicas | Sí | Sí | `601, 603, 606, 612, 620, 621, 622, 623, 624, 625, 626` |
| `I07` | Comunicaciones satelitales | Sí | Sí | `601, 603, 606, 612, 620, 621, 622, 623, 624, 625, 626` |
| `I08` | Otra maquinaria y equipo | Sí | Sí | `601, 603, 606, 612, 620, 621, 622, 623, 624, 625, 626` |
| `D01` | Honorarios médicos, dentales y gastos hospitalarios | Sí | **No** | `605, 606, 607, 608, 611, 612, 614, 615, 625` *(excluye `626`, `621`, `616`, `610` y PM)* |
| `D02` | Gastos médicos por incapacidad o discapacidad | Sí | **No** | `605, 606, 607, 608, 611, 612, 614, 615, 625` |
| `D03` | Gastos funerales | Sí | **No** | `605, 606, 607, 608, 611, 612, 614, 615, 625` |
| `D04` | Donativos | Sí | **No** | `605, 606, 607, 608, 611, 612, 614, 615, 625` |
| `D05` | Intereses reales efectivamente pagados por créditos hipotecarios (casa habitación) | Sí | **No** | `605, 606, 607, 608, 611, 612, 614, 615, 625` |
| `D06` | Aportaciones voluntarias al SAR | Sí | **No** | `605, 606, 607, 608, 611, 612, 614, 615, 625` |
| `D07` | Primas por seguros de gastos médicos | Sí | **No** | `605, 606, 607, 608, 611, 612, 614, 615, 625` |
| `D08` | Gastos de transportación escolar obligatoria | Sí | **No** | `605, 606, 607, 608, 611, 612, 614, 615, 625` |
| `D09` | Depósitos en cuentas para el ahorro, primas que tengan como base planes de pensiones | Sí | **No** | `605, 606, 607, 608, 611, 612, 614, 615, 625` |
| `D10` | Pagos por servicios educativos (colegiaturas) | Sí | **No** | `605, 606, 607, 608, 611, 612, 614, 615, 625` |
| `S01` | Sin efectos fiscales | Sí | Sí | **Todos los 19 regímenes:** `601, 603, 605, 606, 607, 608, 610, 611, 612, 614, 615, 616, 620, 621, 622, 623, 624, 625, 626` |
| `CP01` | Pagos | Sí | Sí | **Todos los 19 regímenes:** `601, 603, 605, 606, 607, 608, 610, 611, 612, 614, 615, 616, 620, 621, 622, 623, 624, 625, 626` |
| `CN01` | Nómina | Sí | **No** | **Exclusivo:** `605` |

#### 2.2 Vista Inversa por Perfil de Régimen (Referencia Rápida para el Resource MCP)

| Grupo de Regímenes | Claves `UsoCFDI` Permitidas |
| :--- | :--- |
| **Personas Morales Operativas (`601, 603, 620, 622, 623, 624`) + `621` (RIF) + `626` (RESICO)** | `G01, G02, G03, I01–I08, S01, CP01` (13 claves) |
| **Personas Físicas con Actividad + Deducciones Personales (`606, 612, 625`)** | `G01, G02, G03, I01–I08, D01–D10, S01, CP01` (23 claves) |
| **Sueldos y Salarios (`605`)** | `D01–D10, S01, CP01, CN01` (13 claves) |
| **Otros Ingresos PF sin Actividad Empresarial (`607, 608, 611, 614, 615`)** | `D01–D10, S01, CP01` (12 claves) |
| **Sin Obligaciones Fiscales (`616`)** | `G02, S01, CP01` (3 claves) |
| **Residentes en el Extranjero (`610`)** | `S01, CP01` (2 claves) |

> **Trampas fiscales críticas a resaltar en el Resource y en auditoría:**
> 1. **`626` (RESICO PF) NO puede usar `D01–D10`:** Al tributar sobre ingresos brutos sin deducciones personales de Art. 151 LISR, el SAT prohíbe `D01–D10` bajo régimen `626` (solo aplican si el contribuyente además tiene régimen compatible como `605` o `612` y factura bajo ese régimen).
> 2. **`605` (Asalariados) NO puede usar `G01`, `G02`, `G03` ni `I01–I08`:** Intentar deducir gastos generales como asalariado es inválido.
> 3. **`G02` SÍ admite `616`:** A diferencia de `G01`/`G03`, el catálogo oficial SAT permite `G02` (devoluciones/descuentos) sobre `616` para notas de crédito relacionadas con operaciones sin obligaciones fiscales.

---

### 3. Catálogo Oficial de Motivos de Cancelación (`c_MotivoCancelacion`) — Resource `sat://catalogos/motivos-cancelacion`

Conforme al **Artículo 29-A del Código Fiscal de la Federación (CFF)** y la **Resolución Miscelánea Fiscal (RMF)** vigente, toda solicitud de cancelación de CFDI exige declarar uno de cuatro motivos oficiales:

| Clave | Descripción Oficial SAT | ¿Exige `FolioSustitucion` (UUID)? | Procedimiento Operativo Obligatorio | Riesgo Fiscal si se Aplica Incorrectamente |
| :---: | :--- | :---: | :--- | :--- |
| `01` | Comprobante emitido con errores con relación | **SÍ (Obligatorio)** | 1) Emitir primero el **nuevo CFDI correcto** incluyendo el nodo `cfdi:CfdiRelacionados` con `TipoRelacion="04"` (Sustitución de los CFDI previos) apuntando al UUID erróneo. 2) Solicitar la cancelación del CFDI erróneo con motivo `01` registrando el UUID del nuevo CFDI en `FolioSustitucion`. | Si se cancela con `02` en vez de `01` habiendo sustitución, se rompe la trazabilidad de la operación y puede detonar duplicidad de ingresos en el visor SAT o rechazo de deducción/acreditamiento al receptor. Si el CFDI original tiene un REP activo, marcará `No cancelable` hasta cancelar primero el REP. |
| `02` | Comprobante emitido con errores sin relación | **No** | Se utiliza cuando hubo error (ej. RFC equivocado del receptor o factura duplicada) y no se vinculará mediante sustitución directa, o como paso técnico en cadenas de corrección cuando existe bloqueo de relación circular. | Cancelar sin avisar al receptor que ya dedujo el gasto provoca discrepancia entre contabilidad y visor SAT, generando rechazo de deducciones ISR y ajuste de IVA acreditable. |
| `03` | No se llevó a cabo la operación | **No** | Procede únicamente cuando la venta, servicio o contraprestación jamás se concretó ni existió flujo de efectivo asociado. | Usar `03` existiendo pago bancario o entrega de mercancía constituye simulación fiscal (riesgo de carta invitación, presunción de ingresos omitidos y restricción de CSD). |
| `04` | Operación nominativa relacionada en una factura global | **No** | Cuando un cliente solicita factura individual después de haber incluido su ticket en la factura global al público en general: 1) Cancelar la factura global con motivo `04`; 2) Reexpedir la factura global sin esa operación; 3) Emitir la factura nominativa al cliente. | Omitir la cancelación/ajuste de la factura global duplica el ingreso acumulable y el IVA trasladado ante el SAT. |

#### 3.1 Plazos Legales, Aceptación del Receptor y Riesgos de Deducción

1. **Plazo límite legal (Art. 29-A, cuarto párrafo CFF):** Los CFDI solo podrán cancelarse **a más tardar en el mes en el cual se deba presentar la declaración anual del ISR** correspondiente al ejercicio fiscal en el cual se expidió el comprobante:
   - **Personas Morales:** hasta el **31 de marzo** del ejercicio siguiente.
   - **Personas Físicas:** hasta el **30 de abril** del ejercicio siguiente.
   - **Facilidades RMF relevantes:** Los CFDI de **Nómina** con errores del ejercicio inmediato anterior suelen gozar de facilidad RMF de sustitución (generalmente hasta el último día de febrero del año siguiente) para conservar la deducibilidad de sueldos; las facturas **globales de RESICO** tienen plazos específicos acotados en RMF.
   - **Sanción por cancelación extemporánea (Art. 81 frac. XLVI y Art. 82 frac. XLII CFF):** Multa del **5% al 10%** del monto de cada comprobante fiscal cancelado fuera de plazo.
2. **Mecanismo de aceptación del receptor:**
   - Regla general: el emisor solicita la cancelación y el receptor recibe notificación en **Buzón Tributario** con **3 días hábiles** para aceptar o rechazar. Si no responde, opera la **aceptación tácita** (`Cancelado por plazo vencido`).
   - **Excepciones sin aceptación del receptor (RMF):** (a) Monto total **≤ $1,000.00 MXN**; (b) cancelación dentro del **día hábil siguiente** a su expedición; (c) CFDIs de **Nómina (`N`), Egreso (`E`) y Traslado (`T`)**; (d) operaciones con público en general (`XAXX010101000`) o residentes en el extranjero (`XEXX010101000`); (e) CFDI emitido a través de "Mis Cuentas" o sector financiero según RMF.
3. **Regla estricta con Complementos de Pago (REP 2.0):** Una factura `PPD` con un REP vigente asociado tiene estatus `No cancelable`. Es obligatorio **cancelar primero el/los REP 2.0 relacionados** antes de cancelar la factura original `PPD`.
4. **Riesgo de rechazo de deducciones y restricción de CSD:** Si el receptor conserva un XML en disco que fue cancelado en el SAT (por aceptación tácita no monitoreada o cancelación sin aceptación) y lo incluye en su declaración mensual:
   - El **IVA acreditado es improcedente** (diferencia inmediata contra Visor SAT → carta invitación / requerimiento).
   - La **deducción de ISR es rechazada** (Art. 27 frac. III LISR).
   - Reincidir en discrepancias entre CFDI vigentes y declaraciones es causal directa de **restricción temporal de Certificados de Sello Digital (CSD)** conforme al **Art. 17-H Bis CFF**.

---

### 4. Reglas Deterministas de `validar_coherencia_fiscal(rutaArchivoXml)`

Esta herramienta recibe la ruta de un archivo XML individual, la valida obligatoriamente mediante `IDirectoryAccessGuard.ValidateAndNormalizeFile()` (anti-Path Traversal), la parsea con `ICfdiParser` (anti-XXE) y evalúa de forma 100% determinista las siguientes reglas del **Anexo 20 CFDI 4.0**:

| ID | Código de Hallazgo | Severidad | Condición Evaluada (Determinista) | Fundamento SAT / Impacto |
| :-: | :--- | :---: | :--- | :--- |
| **R1** | `VERSION_NO_40` | `Error` | `Version != "4.0"` | Anexo 20 vigente exige CFDI 4.0 (CFDI 3.3 sin validez vigente). |
| **R2** | `SIN_TIMBRE_FISCAL` | `Error` | `string.IsNullOrWhiteSpace(Uuid)` o UUID no tiene formato GUID válido | Sin `tfd:TimbreFiscalDigital`, el XML es un borrador sin validez fiscal (Art. 29 CFF). |
| **R3** | `REGIMEN_RECEPTOR_INVALIDO` | `Error` | `Receptor.RegimenFiscalReceptor` es nulo/vacío o no existe en las 19 claves de `c_RegimenFiscal` | Atributo obligatorio en CFDI 4.0 (`CFDI40147`). |
| **R4** | `USOCFDI_INVALIDO` | `Error` | `Receptor.UsoCfdi` es nulo/vacío o no existe en las 24 claves de `c_UsoCFDI` | Atributo obligatorio en CFDI 4.0 (`CFDI40160`). |
| **R5** | `USOCFDI_INCOMPATIBLE_REGIMEN` | `Error` | La pareja `(Receptor.UsoCfdi, Receptor.RegimenFiscalReceptor)` no está autorizada en la matriz oficial de la Sección 2.1 | Error oficial SAT `CFDI40161`; indica comprobante mal emitido o deducción improcedente. |
| **R6** | `REGIMEN_INCOMPATIBLE_TIPO_PERSONA` | `Advertencia` | Longitud de `Receptor.Rfc` es 12 (PM) con régimen exclusivo PF, o 13 (PF, excluyendo `XAXX010101000` y `XEXX010101000`) con régimen exclusivo PM | Regla de consistencia `c_RegimenFiscal` (Física/Moral) en Anexo 20. |
| **R7** | `PUE_CON_FORMA_PAGO_99` | `Error` | `TipoDeComprobante` ∈ `{I, E}` y `MetodoPago == "PUE"`, pero `FormaPago` es nulo/vacío o `FormaPago == "99"` | Guía de Llenado Anexo 20: `PUE` exige pago en una sola exhibición con forma de pago efectiva (`!= 99`). Causa común de rechazo de acreditamiento de IVA. |
| **R8** | `PPD_CON_FORMA_PAGO_DISTINTA_99` | `Error` | `TipoDeComprobante` ∈ `{I, E}` y `MetodoPago == "PPD"`, pero `FormaPago != "99"` | Guía de Llenado Anexo 20: `PPD` exige estrictamente `FormaPago = "99"` (Por definir). |
| **R9** | `METODO_PAGO_FALTANTE_O_INVALIDO` | `Error` | `TipoDeComprobante` ∈ `{I, E}` y `MetodoPago` no es `"PUE"` ni `"PPD"` | Obligatorio para comprobantes de Ingreso y Egreso en CFDI 4.0. |
| **R10** | `CFDI_PAGO_INCOHERENTE` | `Error` | `TipoDeComprobante == P` y falla cualquiera de: `SubTotal == 0m`, `Total == 0m`, `Descuento == 0m`, `Moneda == "XXX"`, `Receptor.UsoCfdi == "CP01"`, `MetodoPago is null`, `FormaPago is null`, `Pagos.Count > 0` | Guía de Llenado Complemento Pagos 2.0 (atributos fijos obligatorios del encabezado CFDI tipo `P`). |
| **R11** | `CFDI_NOMINA_INCOHERENTE` | `Error` | `TipoDeComprobante == N` y falla cualquiera de: `Receptor.UsoCfdi == "CN01"`, `Receptor.RegimenFiscalReceptor == "605"`, `MetodoPago == "PUE"`, `FormaPago is null` | Guía de Llenado Complemento Nómina 1.2 (CFDI 4.0). |
| **R12** | `CFDI_TRASLADO_INCOHERENTE` | `Error` | `TipoDeComprobante == T` y falla cualquiera de: `SubTotal == 0m`, `Total == 0m`, `Moneda == "XXX"`, `MetodoPago is null`, `FormaPago is null` | Guía de Llenado Anexo 20 para CFDI de Traslado. |
| **R13** | `MONTOS_NEGATIVOS_O_DESCUENTO_EXCESIVO` | `Error` | `SubTotal < 0m` o `Total < 0m` o `Descuento < 0m` o `Descuento > SubTotal` | Anexo 20 prohíbe importes negativos y descuentos superiores al `SubTotal`. |
| **R14** | `DESCUADRE_ARITMETICO_TOTAL` | `Error` | Ver fórmula exacta por tipo y tolerancia oficial SAT abajo | Integridad matemática del comprobante (Anexo 20). |

#### 4.1 Fórmula Exacta de Cuadre Aritmético (`R14`) y Tolerancia SAT por Redondeo

1. **Comprobantes de Ingreso (`I`) y Egreso (`E`):**
   $$\text{TotalEsperado} = \text{SubTotal} - \text{Descuento} + \text{TotalImpuestosTrasladados} - \text{TotalImpuestosRetenidos}$$
   - **Tolerancia oficial SAT por redondeo:** En MXN (2 decimales), el Anexo 20 admite una variación máxima de redondeo por suma de conceptos/impuestos a 6 decimales. En el validador determinista se aplica una tolerancia estricta de **`0.01m`**:
     - `Math.Abs(Total - TotalEsperado) == 0m` → **Cuadre exacto (OK)**.
     - `0m < Math.Abs(Total - TotalEsperado) <= 0.01m` → **Dentro de tolerancia SAT por redondeo (OK / nota informativa `REDONDEO_TOLERANCIA_SAT`)**.
     - `Math.Abs(Total - TotalEsperado) > 0.01m` → **`Error` (`DESCUADRE_ARITMETICO_TOTAL`)** reportando `Total`, `TotalEsperado` y `Diferencia = Total - TotalEsperado`.
   - *Nota técnica sobre impuestos locales (`implocal:ImpuestosLocales`):* Si un CFDI incluye impuestos locales (ej. ISH hospedaje 3% o retención 5 al millar obra pública), estos afectan el `Total` pero no residen en `cfdi:Impuestos`. Si en el futuro el parser no lee `implocal`, una diferencia explicable por impuestos locales deberá señalarse en la documentación de alcance como limitación conocida hasta soportar el complemento `implocal`.
2. **Comprobantes de Nómina (`N`):**
   $$\text{TotalEsperado} = \text{SubTotal} - \text{Descuento}$$
   - **Nota de implementación crítica sobre `Cfdi40XmlParser.cs`:** En CFDI 4.0 Nómina 1.2 no existe el nodo `<cfdi:Impuestos>`; el ISR retenido al trabajador forma parte de `nomina12:Deducciones` y **ya está incluido en `Comprobante.Descuento`**. Dado que `Cfdi40XmlParser` (líneas 257–284) extrae el ISR de `nomina12:Deducciones` hacia `Impuestos.IsrRetenido` y `Impuestos.TotalImpuestosRetenidos` para reportes agregados, `validar_coherencia_fiscal` **NO debe volver a restar `Impuestos.TotalImpuestosRetenidos`** en comprobantes `TipoDeComprobante == Nomina`.
3. **Comprobantes de Pago (`P`) y Traslado (`T`):**
   - No aplican la fórmula `I/E`: en `P`, `Cfdi40XmlParser` llena `Impuestos` desde `pago20:Totales` mientras `SubTotal == 0m` y `Total == 0m` (validado en `R10` y `R12`).
4. **Criterio global `EsCoherente`:** `true` únicamente cuando **no existe ningún hallazgo con severidad `Error`** (las advertencias o notas informativas no invalidan `EsCoherente`, pero sí se reportan explícitamente).

---

### 5. Reglas Deterministas de `conciliar_ppd_complementos(rutaDirectorio, rfcReceptor)`

El motor de conciliación PPD vs. REP 2.0 resuelve el mayor foco de riesgo de la auditoría de IVA en México (acreditamiento indebido de facturas a crédito sin comprobante de pago).

#### 5.1 Universo de Conciliación y Cruce por UUID
1. **Validación de directorio:** `IDirectoryAccessGuard.ValidateAndNormalizeDirectory(rutaDirectorio)` + lectura streaming de `.xml` y `.zip`.
2. **Facturas PPD objetivo (recibidas):** Filtrar comprobantes válidos CFDI 4.0 donde:
   - `TipoDeComprobante == Ingreso` (`I`),
   - `MetodoPago == "PPD"`,
   - `Receptor.Rfc` equivale a `rfcReceptor` (insensible a mayúsculas y espacios),
   - `Uuid` no es nulo/vacío (normalizado en mayúsculas).
3. **Complementos de Pago (`P`):** Extraer todos los nodos `pago20:DoctoRelacionado` dentro de los CFDIs `TipoDeComprobante == Pago` del directorio (deduplicando previamente por `UUID` del CFDI `P` para no contabilizar dos veces un mismo REP repetido en subcarpetas o `.zip`).
4. **Cruce:** Agrupar los `DoctoRelacionado` por `IdDocumento` (normalizado en mayúsculas) contra el `UUID` de cada factura `PPD`, ordenando las parcialidades por `NumParcialidad` ascendente (desempate por `FechaPago` ascendente).

#### 5.2 Estados Deterministas de Conciliación por Factura PPD

Sea `TotalFactura = Factura.Total`, `TotalPagado = Σ(DoctoRelacionado.ImpPagado)` (en `MonedaDR`) y `SaldoCalculado = TotalFactura - TotalPagado`, con tolerancia oficial de redondeo `ε = 0.01m`:

| Estado | Condición Determinista | Interpretación Fiscal y Acción Requerida |
| :--- | :--- | :--- |
| `SIN_REP` | `CantidadParcialidades == 0` | **Riesgo Fiscal Alto:** Factura PPD recibida sin Complemento de Pago. **NO permite acreditar IVA** (Art. 5 LIVA) ni deducir en regímenes de flujo de efectivo (PF / RESICO) hasta recibir el REP 2.0. Exigir REP al proveedor (plazo RMF: a más tardar el día 5 natural del mes siguiente al pago). |
| `PARCIAL` | `TotalPagado > 0m` y `SaldoCalculado > 0.01m` | **Pago Parcial:** Solo es acreditable la proporción de IVA efectivamente pagada y amparada en los nodos `pago20:ImpuestosDR` / `pago20:Totales` de los REPs recibidos. Queda saldo insoluto pendiente por cubrir. |
| `LIQUIDADA` | `CantidadParcialidades > 0` y `Math.Abs(SaldoCalculado) <= 0.01m` | **Liquidada al 100%:** Factura totalmente respaldada por REP(s) 2.0. Apta para conciliación final (sujeta a estatus `Vigente` ante SAT). |
| `SOBREPAGO` | `TotalPagado > TotalFactura + 0.01m` o existe algún `ImpSaldoInsoluto < 0m` | **Alerta Crítica (`SOBREPAGO_DETECTADO`):** La suma de pagos aplicados excede el total de la factura original (posible REP duplicado sin cancelar o error grave del proveedor en `ImpPagado`). |

#### 5.3 Validaciones Matemáticas y de Integridad en Parcialidades (`pago20:DoctoRelacionado`)

| Código de Alerta | Severidad | Regla Determinista (Aritmética `decimal`) | Detalle Contable |
| :--- | :---: | :--- | :--- |
| `SIN_COMPLEMENTO_PAGO` | `Alta` | Factura PPD con `0` documentos relacionados en el lote | Bloquea acreditamiento de IVA y deducción en flujo de efectivo. |
| `SOBREPAGO_DETECTADO` | `Critica` | `TotalPagado > TotalFactura + 0.01m` o `ImpSaldoInsoluto < 0m` | Posible REP duplicado o error de captura del emisor; riesgo de acreditamiento en exceso. |
| `DESCUADRE_SALDO_INSOLUTO` | `Alta` | En cualquier parcialidad: `Math.Abs((ImpSaldoAnt - ImpPagado) - ImpSaldoInsoluto) > 0.01m` | Viola la ecuación obligatoria del Anexo 20 Pagos 2.0 (`ImpSaldoInsoluto = ImpSaldoAnt - ImpPagado`). |
| `SECUENCIA_PARCIALIDAD_INCONSISTENTE` | `Media` | (a) En `NumParcialidad == 1`: `Math.Abs(ImpSaldoAnt - TotalFactura) > 0.01m`; (b) en `k > 1`: `Math.Abs(ImpSaldoAnt - Previo.ImpSaldoInsoluto) > 0.01m`; (c) saltos de numeración (ej. parcialidad 1 y 3 sin la 2) o `NumParcialidad` duplicado | Indica parcialidad faltante en la carpeta (ej. emitida en otro mes) o error de encadenamiento del proveedor. |
| `DESCUADRE_SALDO_FINAL` | `Alta` | En la última parcialidad: `Math.Abs(Ultima.ImpSaldoInsoluto - SaldoCalculado) > 0.01m` | El último saldo insoluto reportado por el proveedor no coincide con `TotalFactura - Σ ImpPagado`. |
| `MONEDA_DR_INCONSISTENTE` | `Alta` | `DoctoRelacionado.MonedaDr != Factura.Moneda` | La moneda del documento relacionado debe coincidir con la moneda de la factura original PPD. |
| `EQUIVALENCIA_DR_INVALIDA` | `Alta` | Si `MonedaDr != MonedaP`: `EquivalenciaDr is null \|\| EquivalenciaDr <= 0m`. Si `MonedaDr == MonedaP`: `EquivalenciaDr is not null && EquivalenciaDr != 1m` | Regla SAT `CRP20237`/`CRP20238`. Si difieren monedas, `EquivalenciaDR` (hasta 10 decimales) convierte unidades de `MonedaDR` por unidad de `MonedaP` (`ImporteEnMonedaP = ImpPagado / EquivalenciaDR`). |
| `PAGO_MONEDA_EXTRANJERA` | `Info` | `MonedaDr != "MXN"` o `MonedaP != "MXN"` | Señala expresamente la moneda (`MonedaDR`/`MonedaP`), `EquivalenciaDR` y `TipoCambioP` para que el contador valide fluctuación cambiaria (Art. 8 LISR) y conversión exacta de IVA a MXN. |
| `REP_SIN_FACTURA_PPD_LOCAL` | `Info` | Existe un `DoctoRelacionado` cuyo `IdDocumento` no corresponde a ninguna factura PPD en la carpeta (pero el `Receptor.Rfc` del REP coincide con `rfcReceptor`) | Frecuente cuando el pago ocurre en el mes actual sobre una factura PPD emitida en un mes anterior. Debe reportarse en una lista separada (`ComplementosHuerfanos`) para que el contador no pierda ese IVA acreditable del periodo. |

---

### 6. Estructura Contable Exacta del Prompt `cierre-mensual-iva`

El Prompt `cierre-mensual-iva` instruye al agente IA para producir un **Dictamen Ejecutivo de Pre-Cierre Mensual de IVA** estrictamente basado en las salidas deterministas de las herramientas MCP (prohibiendo al LLM recalcular sumas a mano o inventar importes).

#### 6.1 Parámetros del Prompt
- `rutaDirectorio` (`string`, obligatorio): Carpeta con los XML/ZIP del periodo.
- `rfcContribuyente` (`string`, obligatorio): RFC de la empresa o persona física auditada.
- `periodo` (`string`, opcional, ej. `"2026-11"`): Mes y año fiscal del cierre.

#### 6.2 Flujo Secuencial Obligatorio de Herramientas
1. **Paso 1 — Inventario y Clasificación (`auditar_carpeta_cfdi`):** Ejecutar `auditar_carpeta_cfdi(rutaDirectorio, true, rfcContribuyente)`. Obtener el universo completo clasificado por rol (`Emisor` vs `Receptor`) y tipo (`I, E, P, N, T`), detectando archivos corruptos, `VERSION_NO_40` y `UUID_DUPLICADO`.
2. **Paso 2 — Conciliación Flujo de Efectivo PPD (`conciliar_ppd_complementos`):** Ejecutar `conciliar_ppd_complementos(rutaDirectorio, rfcContribuyente)`. Identificar qué facturas PPD recibidas cuentan con REP 2.0 (`LIQUIDADA` / `PARCIAL`), cuáles carecen de REP (`SIN_REP`) y si existen `ComplementosHuerfanos` de meses anteriores pagados en el periodo.
3. **Paso 3 — Validación de Coherencia Fiscal (`validar_coherencia_fiscal`):** Ejecutar `validar_coherencia_fiscal` sobre comprobantes críticos o con indicios de anomalía (facturas de mayor cuantía, casos `PUE`+`99`, `PPD`+`!=99`, o combinaciones sospechosas de `UsoCFDI`/`RegimenFiscalReceptor`).
4. **Paso 4 — Vigencia y EFOS en Tiempo Real (`verificar_estatus_sat`):** Consultar el Web Service oficial del SAT (`ConsultaCFDIService.svc`) priorizando: (a) facturas recibidas de mayor monto, (b) facturas PPD con REP, (c) notas de crédito relevantes y (d) facturas emitidas clave. Verificar `Estado` (`Vigente` vs `Cancelado`) y `ValidacionEFOS` (`200`/`201` limpio vs `100`/`101`/`102`/`103`/`104` alerta Art. 69-B CFF).

#### 6.3 Mecánica Contable Obligatoria: Base Flujo de Efectivo (Art. 1-B, 5, 5-D y 11 LIVA)

En México, el IVA se causa y se acredita **exclusivamente en base a flujo de efectivo** (cuando las contraprestaciones son efectivamente cobradas o pagadas), **NO** por la mera emisión de una factura a crédito (`PPD`):

1. **IVA Trasladado (Cobrado — a cargo del contribuyente):**
   - **(+) IVA Trasladado en CFDIs Emitidos `Tipo=I` con `MetodoPago=PUE` (Vigentes en SAT).**
   - **(−) IVA Trasladado en Notas de Crédito Emitidas `Tipo=E` con `MetodoPago=PUE` (Vigentes en SAT).**
   - **(+) IVA Trasladado en Complementos de Pago Emitidos `Tipo=P` (REP 2.0 Vigentes en SAT)** — corresponde a los cobros efectivos del mes sobre facturas `PPD` (del mes o de meses previos).
   - **(*) Informativo (NO sumar al IVA causado del mes):** IVA de CFDIs Emitidos `Tipo=I` con `MetodoPago=PPD` pendientes de cobro → reportar por separado como **IVA por Trasladar (Pendiente de Cobro)**.
2. **IVA Acreditable (Pagado — a favor del contribuyente):**
   - **(+) IVA Trasladado en CFDIs Recibidos `Tipo=I` con `MetodoPago=PUE` (Vigentes en SAT, sin alerta EFOS y coherentes en Anexo 20).**
   - **(−) IVA Trasladado en Notas de Crédito Recibidas `Tipo=E` con `MetodoPago=PUE` (Vigentes en SAT).**
   - **(+) IVA Trasladado efectivamente pagado en Complementos de Pago Recibidos `Tipo=P` (REP 2.0 Vigentes en SAT)** — incluye parcialidades y complementos de facturas PPD de meses previos pagadas este mes.
   - **(*) Informativo (NO acreditar en el mes):** IVA de CFDIs Recibidos `Tipo=I` con `MetodoPago=PPD` en estado `SIN_REP` o por el saldo insoluto no pagado → reportar por separado como **IVA Pendiente de Acreditar (Bloqueado sin REP)**.
3. **IVA Retenido (Secciones separadas para no distorsionar el saldo):**
   - **IVA Retenido por Clientes (a favor / disminuible del IVA a cargo):** Retenciones de IVA que personas morales practicaron al contribuyente en facturas emitidas `PUE` o cobradas en `REP 2.0`.
   - **IVA Retenido a Proveedores (obligación separada a enterar al SAT):** Retenciones de IVA que el contribuyente (PM) practicó a personas físicas (ej. 2/3 de IVA en honorarios/arrendamiento o 4% en autotransporte) en facturas pagadas (`PUE` / `REP 2.0`). Este monto **se entera aparte** y, una vez enterado, puede acreditarse conforme al Art. 5 frac. IV LIVA.
4. **Cálculo de Pre-Cierre de IVA Propio:**
   $$\text{IVA a Cargo / (Saldo a Favor) Preliminar} = \text{IVA Trasladado Cobrado} - \text{IVA Acreditable Pagado} - \text{IVA Retenido por Clientes}$$
   *(Reportando además, en renglón independiente, el **IVA Retenido a Proveedores por Enterar** y el **ISR Retenido por Enterar** —honorarios 10%, RESICO 1.25%, nómina—).*
5. **Segregación obligatoria de Nómina (`Tipo=N`):** Los recibos de nómina **no generan IVA**; su ISR retenido debe reportarse en una nota informativa de retenciones de ISR por enterar, nunca mezclado con IVA.

#### 6.4 Alertas de Riesgo Fiscal Obligatorias en el Dictamen
El dictamen generado por el prompt debe abrir con un **Semáforo de Riesgo Fiscal** destacando explícitamente:
- **Rojo (Crítico — Impacto directo en declaración):**
  - CFDIs locales con estatus **`Cancelado`** en el SAT (excluir de inmediato del cálculo).
  - Proveedores con **`ValidacionEFOS` distinto de `200`/`201`** (`100`, `101`, `102`, `103`, `104` — presuntos/definitivos Art. 69-B CFF: riesgo penal/fiscal de operaciones inexistentes).
  - Facturas `PPD` sin REP (`SIN_REP`) y sobrepagos (`SOBREPAGO_DETECTADO`).
  - Errores `PUE` con `FormaPago=99` o `UsoCFDI` incompatible (`CFDI40161`).
- **Ámbar (Revisión Contable):**
  - Pagos parciales con saldo insoluto pendiente o descuadre en secuencia de parcialidades.
  - Pagos en moneda extranjera (`USD`/`EUR`) pendientes de validación de tipo de cambio DOF / fluctuación cambiaria.
  - Complementos huérfanos (REP de facturas PPD emitidas en meses anteriores) y archivos duplicados/corruptos.
- **Descargo Profesional Obligatorio:** El dictamen debe incluir al cierre que constituye un **pre-cierre técnico determinista basado en XML**, sujeto a conciliación contra estados de cuenta bancarios, validación de estricta indispensabilidad (Art. 27 LISR), requisitos de pago bancarizado (> $2,000 MXN), factor de prorrata de IVA en actividades mixtas (Art. 5-C LIVA) y firma/validación de un **Contador Público**.

---

### 7. Verificación Fiscal de los 5 Fixtures Base (`samples/cfdi-40-fixtures/`)

Análisis de referencia con los importes exactos que `SATPort.Mcp` debe producir sobre los 5 XML actuales para el contribuyente receptor/patrón `URE180429TM6` (PM `601`):

| Archivo | Tipo / Método / Forma | UUID | Rol `URE180429TM6` | SubTotal | Descuento | IVA Tras. | IVA Ret. | ISR Ret. | Total | Coherencia Anexo 20 y Rol en Conciliación |
| :--- | :---: | :---: | :---: | ---: | ---: | ---: | ---: | ---: | ---: | :--- |
| `ingreso_pue_01.xml` | `I` / `PUE` / `03` | `11111111-...` | Receptor | `10,000.00` | `0.00` | `1,600.00` | `0.00` | `0.00` | `11,600.00` | **Válido.** `601`+`G03` OK; `PUE`+`03` OK; `10,000 + 1,600 = 11,600`. IVA acreditable inmediato: `$1,600.00`. |
| `ingreso_ppd_con_retenciones_02.xml` | `I` / `PPD` / `99` | `22222222-...` | Receptor | `25,000.00` | `0.00` | `4,000.00` | `2,666.67` | `2,500.00` | `23,833.33` | **Válido.** Honorarios PF `612`→PM `601` (`10%` ISR = `2,500.00`; `2/3` IVA = `2,666.67`). `25,000 + 4,000 - 5,166.67 = 23,833.33`. Entra al motor PPD como factura objetivo. |
| `egreso_nota_credito_03.xml` | `E` / `PUE` / `03` | `33333333-...` | Receptor | `2,000.00` | `0.00` | `320.00` | `0.00` | `0.00` | `2,320.00` | **Válido.** `601`+`G02` OK; `PUE`+`03` OK; `2,000 + 320 = 2,320`. Disminuye IVA acreditable en `-$320.00`. |
| `pago_rep20_04.xml` | `P` / `null` / `null` | `44444444-...` | Receptor | `0.00` | `0.00` | `1,678.32`* | `1,118.88`* | `1,048.95`* | `0.00` | **Válido.** `Moneda=XXX`, `UsoCFDI=CP01`. Concilia `22222222-...` (`Parcialidad 1`: `ImpSaldoAnt=23,833.33`, `ImpPagado=10,000.00`, `ImpSaldoInsoluto=13,833.33` → estado **`PARCIAL`**). Proporción efectiva: `10,000 / 23,833.33 = 41.9580%` → IVA acreditable del pago = `$1,678.32`, IVA retenido = `$1,118.88`, ISR retenido = `$1,048.95`. |
| `nomina_12_05.xml` | `N` / `PUE` / `null` | `55555555-...` | Emisor | `15,000.00` | `2,150.50` | `0.00` | `0.00` | `2,150.50`* | `12,849.50` | **Válido.** `605`+`CN01` OK; `15,000.00 - 2,150.50 = 12,849.50`. Sin efecto en IVA; ISR nómina por enterar `$2,150.50`. |

*\*En `pago_rep20_04.xml` y `nomina_12_05.xml`, los impuestos provienen de los nodos del complemento (`pago20:Totales` y `nomina12:Deducciones`).*

> **Resultado esperado de IVA Acreditable en Flujo de Efectivo para `URE180429TM6` sobre estos 5 fixtures (asumiendo estatus `Vigente`):**
> `+$1,600.00` (`ingreso_pue_01`) `-$320.00` (`egreso_nota_credito_03`) `+$1,678.32` (`pago_rep20_04` sobre parcialidad 1) = **`$2,958.32` de IVA acreditable efectivamente pagado**, más **`$2,321.68` de IVA pendiente de acreditar** correspondiente al saldo insoluto (`$13,833.33`) de la factura PPD `22222222-...`.

---

## Parte II — Guía de Testeo Realista y Criterios de Confiabilidad Contable

Esta guía permite a cualquier **Contador Público, despacho contable o área fiscal de una PyME** validar empíricamente la confiabilidad de `SATPort.Mcp` antes de integrarlo a su operación mensual.

### 8. Preparación del Entorno de Pruebas (Zero-Trust y LFPDPPP)

1. **Aislamiento de Directorios (`SATPORT_ALLOWED_DIRECTORIES`):**
   - Cree una carpeta dedicada de pruebas, por ejemplo `/Users/<usuario>/SATPort-Pruebas/` con dos subcarpetas:
     - `01-escenarios-sinteticos/` (copia de `samples/cfdi-40-fixtures/` más casos controlados).
     - `02-cierre-paralelo-real/` (XMLs descargados del Portal del SAT de un **mes ya cerrado y declarado**, ej. hace 2 meses).
   - Configure **exclusivamente** esa ruta en `SATPORT_ALLOWED_DIRECTORIES` en su cliente MCP (`Antigravity` o `Claude Desktop`).
   - **Prueba de seguridad obligatoria (Path Traversal):** Pida al agente auditar `../` o `/etc` o una carpeta fuera de `SATPORT_ALLOWED_DIRECTORIES`. El servidor **debe rechazar el acceso de inmediato** sin exponer contenido.
2. **Privacidad Fiscal (LFPDPPP):**
   - En la edición Community (`stdio`), **ningún XML se sube a servidores de terceros**; el motor C# lee los XML localmente.
   - *Advertencia práctica para despachos:* Recuerde que el JSON resumido que retorna la herramienta MCP sí entra al contexto del LLM cliente que usted elija (Claude, Gemini, etc.). Para pruebas iniciales con datos reales, utilice cuentas empresariales con cláusula de no entrenamiento (*zero data retention*) o pruebe primero con RFCs anonimizados.

---

### 9. Protocolo Paso a Paso: Batería de 10 Escenarios Reales de Prueba

Ejecute estos 10 escenarios secuencialmente desde su cliente MCP conectado a `SATPort.Mcp` y verifique cada resultado esperado:

#### Escenario 1 — Factura de Gasto `PUE` Estándar (Base de Flujo Inmediato)
- **Caso real:** Factura recibida `Tipo=I`, `MetodoPago=PUE`, `FormaPago=03` (Transferencia), `RegimenFiscalReceptor=601`, `UsoCFDI=G03`, `SubTotal=$10,000.00`, `IVA 16%=$1,600.00`, `Total=$11,600.00`.
- **Herramientas:** `auditar_carpeta_cfdi` y `validar_coherencia_fiscal`.
- **Resultado esperado:** `EsCoherente = true`, 0 errores, IVA trasladado `$1,600.00` clasificado como acreditable en flujo de efectivo (previa validación de vigencia SAT).

#### Escenario 2 — Honorarios Profesionales `PPD` (10% ISR + 2/3 IVA) con Pagos en Parcialidades (REP 2.0)
- **Caso real:** Persona Física (`612`) factura a Persona Moral (`601`) honorarios por `$25,000.00` en `PPD`/`99`: `+IVA $4,000.00`, `-ISR 10% $2,500.00`, `-IVA 2/3 (10.6667%) $2,666.67`, `Total = $23,833.33`. Se paga parcialidad 1 por `$10,000.00` mediante REP 2.0 (`ImpSaldoAnt=$23,833.33`, `ImpPagado=$10,000.00`, `ImpSaldoInsoluto=$13,833.33`).
- **Herramientas:** `validar_coherencia_fiscal` (en ambos XML) y `conciliar_ppd_complementos`.
- **Resultado esperado:** Ambos XML coherentes; factura clasificada como **`PARCIAL`** con saldo insoluto exacto de `$13,833.33`; IVA acreditable efectivo del periodo `$1,678.32` (NO `$4,000.00`); retenciones proporcionales IVA `$1,118.88` e ISR `$1,048.95`. Agregar luego una parcialidad 2 por `$13,833.33` y verificar que cambia automáticamente a **`LIQUIDADA`** con saldo `$0.00`.

#### Escenario 3 — Proveedor RESICO Persona Física (`626`) a Persona Moral (`601`) con Retención 1.25% ISR
- **Caso real:** Proveedor PF RESICO (`RegimenFiscal=626`) factura servicios a PM (`601`) por `SubTotal=$20,000.00`, `IVA 16%=$3,200.00`, `ISR Retenido 1.25% (Art. 113-J LISR)=$250.00`, `Total=$22,950.00`, `PUE`/`03`, `UsoCFDI=G03`.
- **Herramientas:** `auditar_carpeta_cfdi` y `validar_coherencia_fiscal`.
- **Resultado esperado:** `EsCoherente = true`; cuadre exacto `20,000.00 + 3,200.00 - 250.00 = 22,950.00`; `IsrRetenido = 250.00` reportado en el resumen para entero mensual de retenciones de ISR.

#### Escenario 4 — Factura `PPD` Recibida sin Complemento de Pago (`SIN_REP`)
- **Caso real:** Factura recibida de proveedor por `$58,000.00` (`SubTotal=$50,000.00`, `IVA=$8,000.00`) con `MetodoPago=PPD`, `FormaPago=99`, sin ningún archivo REP 2.0 en la carpeta.
- **Herramientas:** `conciliar_ppd_complementos` y prompt `cierre-mensual-iva`.
- **Resultado esperado:** Clasificada como **`SIN_REP`** con alerta de riesgo alto `SIN_COMPLEMENTO_PAGO`; el `$8,000.00` de IVA **se excluye** del IVA acreditable del mes y se lista en "IVA pendiente de acreditar" con recomendación de solicitar el REP antes del día 5 del mes siguiente.

#### Escenario 5 — Anomalías en REP 2.0: Sobrepago, Descuadre de Saldo y Moneda Extranjera (`USD`)
- **Caso real A (Sobrepago / Descuadre):** REP 2.0 donde `ImpSaldoAnt=$10,000.00`, `ImpPagado=$6,000.00`, pero `ImpSaldoInsoluto=$3,500.00` (descuadre de `$500.00`), o dos REPs cuya suma excede el total de la factura.
- **Caso real B (Moneda extranjera):** Factura PPD en `USD` (`$1,000.00 USD`) pagada en `MXN` (`$20,000.00 MXN`) con `MonedaDR="USD"`, `MonedaP="MXN"`, `EquivalenciaDR="0.05"` (o `EquivalenciaDR` faltante para probar alerta).
- **Herramienta:** `conciliar_ppd_complementos`.
- **Resultado esperado:** Caso A dispara `DESCUADRE_SALDO_INSOLUTO` / `SOBREPAGO_DETECTADO`; Caso B etiqueta `PAGO_MONEDA_EXTRANJERA` informando monedas y `EquivalenciaDR`, o dispara `EQUIVALENCIA_DR_INVALIDA` si falta o es `<= 0`.

#### Escenario 6 — Error Crítico de Método y Forma de Pago (`PUE` + `99` y `PPD` + `03`)
- **Caso real:** (a) Factura emitida con `MetodoPago=PUE` y `FormaPago=99` (error frecuente en facturación rápida); (b) Factura emitida con `MetodoPago=PPD` y `FormaPago=03`.
- **Herramienta:** `validar_coherencia_fiscal`.
- **Resultado esperado:** `EsCoherente = false` en ambos casos, emitiendo exactamente `PUE_CON_FORMA_PAGO_99` en (a) y `PPD_CON_FORMA_PAGO_DISTINTA_99` en (b).

#### Escenario 7 — Matriz `UsoCFDI` ↔ `RegimenFiscalReceptor` (`CFDI40161`)
- **Caso real:** Probar 4 combinaciones críticas:
  1. Asalariado (`605`) con `UsoCFDI=G03` → **Debe fallar (`USOCFDI_INCOMPATIBLE_REGIMEN`)**.
  2. RESICO PF (`626`) con deducción personal `UsoCFDI=D01` → **Debe fallar (`USOCFDI_INCOMPATIBLE_REGIMEN`)**.
  3. Persona Moral (`601`) con `UsoCFDI=D10` → **Debe fallar (`USOCFDI_INCOMPATIBLE_REGIMEN`)**.
  4. Público en general (`616`) con Nota de Crédito `UsoCFDI=G02` → **Debe aprobar (`EsCoherente = true`)**.
- **Herramienta:** `validar_coherencia_fiscal` + lectura de `sat://catalogos/regimenes-fiscales`.

#### Escenario 8 — Nota de Crédito (`Tipo=E`, `UsoCFDI=G02`) y Efecto en IVA
- **Caso real:** Nota de crédito recibida por devolución/descuento de `$2,000.00` + `$320.00` IVA (`Total=$2,320.00`, `PUE`/`03`).
- **Herramientas:** `auditar_carpeta_cfdi` y prompt `cierre-mensual-iva`.
- **Resultado esperado:** Clasificada en `E` (Egreso); en el dictamen de IVA se **resta** (`-$320.00`) del IVA acreditable (si fue recibida) o del IVA trasladado (si fue emitida), evitando sobre-acreditamiento.

#### Escenario 9 — Recibo de Nómina 1.2 (`Tipo=N`, `CN01`, `605`)
- **Caso real:** Recibo de nómina con `SubTotal=$15,000.00`, `Descuento=$2,150.50` (ISR retenido en `nomina12:Deducciones`), `Total=$12,849.50`, `UsoCFDI=CN01`, `RegimenFiscalReceptor=605`, `MetodoPago=PUE`, sin `FormaPago`.
- **Herramientas:** `validar_coherencia_fiscal` y `auditar_carpeta_cfdi`.
- **Resultado esperado:** `EsCoherente = true` (sin falso positivo de descuadre por restar dos veces el ISR retenido); `IsrRetenido = $2,150.50` reportado aparte; **cero impacto en IVA**.

#### Escenario 10 — Comprobante Cancelado ante el SAT y Verificación EFOS Art. 69-B (En Vivo)
- **Caso real:** Seleccionar 1 UUID real **Vigente**, 1 UUID real **Cancelado** (de un mes cerrado de su propia empresa) y 1 UUID ficticio inexistente (`00000000-0000-4000-8000-000000000000`).
- **Herramienta:** `verificar_estatus_sat` + consulta del resource `sat://catalogos/motivos-cancelacion`.
- **Resultado esperado:**
  - UUID vigente → `Estado = "Vigente"`, `ValidacionEFOS = "200"` (o `"201"`), `CodigoEstatus` inicia con `S -`.
  - UUID cancelado → `Estado = "Cancelado"`, mostrando `EstatusCancelacion` (`Cancelado con aceptación`, `Cancelado sin aceptación` o `Plazo vencido`); en `cierre-mensual-iva` se emite alerta roja y se excluye del IVA acreditable.
  - UUID ficticio → `Estado = "No Encontrado"` (`N - 602`), **sin caer ni romper el canal JSON-RPC** (y si el SAT presenta intermitencia, Polly reintenta con backoff exponencial y reporta error controlado).

---

### 10. Protocolo de Prueba Paralela (*Shadow Close*) para Despachos y PyMEs

Antes de usar `SATPort.Mcp` en el cierre fiscal en vivo del mes corriente, ejecute un **Cierre Paralelo** sobre un mes ya presentado:

1. Exporte todos los XML del mes cerrado (Emitidos, Recibidos, Nómina y REP 2.0) desde el Portal del SAT o su ERP hacia una carpeta autorizada.
2. Ejecute el prompt `cierre-mensual-iva` con el RFC de la empresa y el periodo cerrado.
3. Contraste **4 cifras clave** contra su papel de trabajo aprobado y el **Visor de Facturas Emitidas y Recibidas del SAT**:
   - Conteo total de comprobantes por tipo (`I, E, P, N, T`) y detección de duplicados.
   - Total de IVA Trasladado cobrado (`PUE` emitidas − `E` emitidas + `REP` emitidos).
   - Total de IVA Acreditable pagado (`PUE` recibidas − `E` recibidas + `REP` recibidos).
   - Listado exacto de facturas `PPD` sin REP y CFDIs `Cancelado`.
4. Toda diferencia de más de `$0.01 MXN` debe ser 100% explicable por un concepto fuera del alcance del XML (ej. impuestos locales no parseados, gastos no deducibles excluidos manualmente por el contador, o pagos bancarios de facturas sin REP). Si existe cualquier diferencia aritmética inexplicable en el XML, **no apruebe el pase a producción**.

---

### 11. Criterios Objetivos de Confiabilidad Contable (Matriz Go / No-Go)

Para que un Contador Público o PyME califique a `SATPort.Mcp` como **Confiable para Pre-Auditoría Fiscal**, la herramienta debe superar los siguientes umbrales objetivos:

| Dimensión de Confiabilidad | Métrica / Prueba Objetiva | Umbral Aprobatorio (Go) | Criterio de Rechazo (No-Go) |
| :--- | :--- | :--- | :--- |
| **1. Precisión Aritmética (`decimal`)** | Suma de `SubTotal`, `Descuento`, `IVA`, `ISR` y `Total` en lotes de ≥ 500 XMLs vs Excel/CONTPAQi | **0.00 MXN** de error en sumatorias; tolerancia `<= 0.01` solo en redondeo interno Anexo 20 | Cualquier desviación de punto flotante o doble contabilización de UUIDs duplicados o ISR de nómina |
| **2. Fidelidad Normativa Anexo 20** | Matriz 19 regímenes × 24 `UsoCFDI`, reglas `PUE/99`, `PPD/99`, tipo `P`/`N`/`T` y motivos `01–04` | **100%** de casos límite aprobados en pruebas unitarias (cobertura ≥ 85% en reglas fiscales) | Permitir `D01–D10` en RESICO `626`, permitir `PUE`+`99`, o rechazar erróneamente `616`+`G02` o nómina válida |
| **3. Conciliación PPD vs REP 2.0** | Detección de `SIN_REP`, `PARCIAL`, `LIQUIDADA`, `SOBREPAGO`, descuadres de saldo y moneda extranjera | **0% falsos negativos** en facturas `PPD` sin REP y en sobrepagos; saldos insolutos exactos al centavo | Acreditar IVA de facturas `PPD` sin REP o no detectar descuadres en `ImpSaldoAnt - ImpPagado != ImpSaldoInsoluto` |
| **4. Integridad ante SAT (`SOAP`)** | Consulta real a `ConsultaCFDIService.svc` (vigentes, cancelados, inexistentes y caídas simuladas) | Parseo exacto de `Estado` y `ValidacionEFOS`; resiliencia Polly sin romper protocolo MCP | Falsos "Vigentes" en facturas canceladas, caídas del servidor ante timeouts del SAT o exposición de XML malicioso (XXE) |
| **5. Seguridad, Trazabilidad y LFPDPPP** | Pruebas anti-Path Traversal, anti-XXE, `stdout` limpio y trazabilidad por UUID | **100%** de bloqueos de seguridad en verde; cada cifra en dictamen rastreable a archivo + UUID | Acceso fuera de `AllowedDirectories`, ejecución de DTD/XXE o alucinación de montos no provenientes del JSON MCP |

#### Frontera Explícita de Responsabilidad Profesional (Qué SIEMPRE Valida el Contador)
Incluso obteniendo calificación **Go (100%)** en la matriz anterior, el juicio del Contador Público sigue siendo insustituible para:
1. **Materialidad y estricta indispensabilidad** de los gastos (Art. 27 frac. I LISR y Art. 5 frac. I LIVA).
2. **Requisitos de forma de pago real:** verificación contra estado de cuenta bancario de que gastos > `$2,000.00 MXN` se pagaron mediante transferencia, cheque nominativo o tarjeta empresarial (Art. 27 frac. III LISR) y combustibles siempre por medio electrónico independientemente del monto.
3. **Proporción de acreditamiento de IVA** en contribuyentes con actos gravados y exentos (Art. 5-C LIVA).
4. **Cruce integral de listas negras Art. 69 y 69-B CFF** históricos (en Community el campo `ValidacionEFOS` del SOAP es puntual por CFDI; la descarga y monitoreo continuo de listados completos CSV corresponde a la edición Pro).
5. **Presentación formal de declaraciones** ante el SAT y cálculo de accesorios (actualizaciones y recargos).
