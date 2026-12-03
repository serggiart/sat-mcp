namespace SATPort.Mcp.Domain.Catalogos;

public sealed record RegimenFiscalInfo(
    string Clave,
    string Descripcion,
    bool AplicaPersonaFisica,
    bool AplicaPersonaMoral,
    IReadOnlyList<string> UsosCfdiPermitidos);

public sealed record UsoCfdiInfo(
    string Clave,
    string Descripcion,
    bool AplicaPersonaFisica,
    bool AplicaPersonaMoral,
    IReadOnlyList<string> RegimenesReceptorPermitidos);

/// <summary>
/// Catálogos oficiales vigentes SAT CFDI 4.0 (Anexo 20): <c>c_RegimenFiscal</c> (19 claves)
/// y matriz de compatibilidad <c>c_UsoCFDI</c> (24 claves) ↔ <c>RegimenFiscalReceptor</c> (regla CFDI40161).
/// </summary>
public static class RegimenesFiscalesCatalogo
{
    private static readonly string[] TodosLosRegimenes =
    [
        "601", "603", "605", "606", "607", "608", "610", "611", "612",
        "614", "615", "616", "620", "621", "622", "623", "624", "625", "626"
    ];

    private static readonly string[] RegimenesGastosEInversiones =
    [
        "601", "603", "606", "612", "620", "621", "622", "623", "624", "625", "626"
    ];

    private static readonly string[] RegimenesDevolucionesG02 =
    [
        "601", "603", "606", "612", "616", "620", "621", "622", "623", "624", "625", "626"
    ];

    private static readonly string[] RegimenesDeduccionesPersonales =
    [
        "605", "606", "607", "608", "611", "612", "614", "615", "625"
    ];

    private static readonly IReadOnlyList<UsoCfdiInfo> UsosLista =
    [
        new("G01", "Adquisición de mercancías", true, true, RegimenesGastosEInversiones),
        new("G02", "Devoluciones, descuentos o bonificaciones", true, true, RegimenesDevolucionesG02),
        new("G03", "Gastos en general", true, true, RegimenesGastosEInversiones),
        new("I01", "Construcciones", true, true, RegimenesGastosEInversiones),
        new("I02", "Mobiliario y equipo de oficina por inversiones", true, true, RegimenesGastosEInversiones),
        new("I03", "Equipo de transporte", true, true, RegimenesGastosEInversiones),
        new("I04", "Equipo de cómputo y accesorios", true, true, RegimenesGastosEInversiones),
        new("I05", "Dados, troqueles, moldes, matrices y herramental", true, true, RegimenesGastosEInversiones),
        new("I06", "Comunicaciones telefónicas", true, true, RegimenesGastosEInversiones),
        new("I07", "Comunicaciones satelitales", true, true, RegimenesGastosEInversiones),
        new("I08", "Otra maquinaria y equipo", true, true, RegimenesGastosEInversiones),
        new("D01", "Honorarios médicos, dentales y gastos hospitalarios", true, false, RegimenesDeduccionesPersonales),
        new("D02", "Gastos médicos por incapacidad o discapacidad", true, false, RegimenesDeduccionesPersonales),
        new("D03", "Gastos funerales", true, false, RegimenesDeduccionesPersonales),
        new("D04", "Donativos", true, false, RegimenesDeduccionesPersonales),
        new("D05", "Intereses reales efectivamente pagados por créditos hipotecarios (casa habitación)", true, false, RegimenesDeduccionesPersonales),
        new("D06", "Aportaciones voluntarias al SAR", true, false, RegimenesDeduccionesPersonales),
        new("D07", "Primas por seguros de gastos médicos", true, false, RegimenesDeduccionesPersonales),
        new("D08", "Gastos de transportación escolar obligatoria", true, false, RegimenesDeduccionesPersonales),
        new("D09", "Depósitos en cuentas para el ahorro, primas que tengan como base planes de pensiones", true, false, RegimenesDeduccionesPersonales),
        new("D10", "Pagos por servicios educativos (colegiaturas)", true, false, RegimenesDeduccionesPersonales),
        new("S01", "Sin efectos fiscales", true, true, TodosLosRegimenes),
        new("CP01", "Pagos", true, true, TodosLosRegimenes),
        new("CN01", "Nómina", true, false, ["605"])
    ];

    private static readonly IReadOnlyList<RegimenFiscalInfo> RegimenesLista = BuildRegimenes();

    private static readonly Dictionary<string, RegimenFiscalInfo> RegimenesPorClave =
        RegimenesLista.ToDictionary(static r => r.Clave, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, UsoCfdiInfo> UsosPorClave =
        UsosLista.ToDictionary(static u => u.Clave, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, HashSet<string>> MatrizUsoARegimenes =
        UsosLista.ToDictionary(
            static u => u.Clave,
            static u => new HashSet<string>(u.RegimenesReceptorPermitidos, StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyList<RegimenFiscalInfo> BuildRegimenes()
    {
        var definiciones = new (string Clave, string Descripcion, bool Fisica, bool Moral)[]
        {
            ("601", "General de Ley Personas Morales", false, true),
            ("603", "Personas Morales con Fines no Lucrativos", false, true),
            ("605", "Sueldos y Salarios e Ingresos Asimilados a Salarios", true, false),
            ("606", "Arrendamiento", true, false),
            ("607", "Régimen de Enajenación o Adquisición de Bienes", true, false),
            ("608", "Demás ingresos", true, false),
            ("610", "Residentes en el Extranjero sin Establecimiento Permanente en México", true, true),
            ("611", "Ingresos por Dividendos (socios y accionistas)", true, false),
            ("612", "Personas Físicas con Actividades Empresariales y Profesionales", true, false),
            ("614", "Ingresos por intereses", true, false),
            ("615", "Régimen de los ingresos por obtención de premios", true, false),
            ("616", "Sin obligaciones fiscales", true, false),
            ("620", "Sociedades Cooperativas de Producción que optan por diferir sus ingresos", false, true),
            ("621", "Incorporación Fiscal", true, false),
            ("622", "Actividades Agrícolas, Ganaderas, Silvícolas y Pesqueras", false, true),
            ("623", "Opcional para Grupos de Sociedades", false, true),
            ("624", "Coordinados", false, true),
            ("625", "Régimen de las Actividades Empresariales con ingresos a través de Plataformas Tecnológicas", true, false),
            ("626", "Régimen Simplificado de Confianza", true, true)
        };

        return definiciones
            .Select(def => new RegimenFiscalInfo(
                Clave: def.Clave,
                Descripcion: def.Descripcion,
                AplicaPersonaFisica: def.Fisica,
                AplicaPersonaMoral: def.Moral,
                UsosCfdiPermitidos: UsosLista
                    .Where(u => u.RegimenesReceptorPermitidos.Contains(def.Clave, StringComparer.OrdinalIgnoreCase))
                    .Select(static u => u.Clave)
                    .ToArray()))
            .ToArray();
    }

    public static IReadOnlyList<RegimenFiscalInfo> ObtenerTodosLosRegimenes() => RegimenesLista;

    public static IReadOnlyList<UsoCfdiInfo> ObtenerTodosLosUsosCfdi() => UsosLista;

    public static bool TryGetRegimen(string? clave, out RegimenFiscalInfo? regimen)
    {
        if (string.IsNullOrWhiteSpace(clave))
        {
            regimen = null;
            return false;
        }

        return RegimenesPorClave.TryGetValue(clave.Trim(), out regimen);
    }

    public static bool TryGetUsoCfdi(string? clave, out UsoCfdiInfo? usoCfdi)
    {
        if (string.IsNullOrWhiteSpace(clave))
        {
            usoCfdi = null;
            return false;
        }

        return UsosPorClave.TryGetValue(clave.Trim(), out usoCfdi);
    }

    /// <summary>
    /// Valida la matriz oficial SAT CFDI 4.0 <c>UsoCFDI</c> ↔ <c>RegimenFiscalReceptor</c> (regla CFDI40161).
    /// </summary>
    public static bool EsUsoCfdiPermitidoParaRegimen(string? usoCfdi, string? regimenFiscal)
    {
        if (string.IsNullOrWhiteSpace(usoCfdi) || string.IsNullOrWhiteSpace(regimenFiscal))
        {
            return false;
        }

        return MatrizUsoARegimenes.TryGetValue(usoCfdi.Trim(), out var regimenesPermitidos)
            && regimenesPermitidos.Contains(regimenFiscal.Trim());
    }

    /// <summary>
    /// Verifica si el tipo de persona inferido de la longitud del RFC (12 = Moral, 13 = Física)
    /// es congruente con el régimen fiscal. Los RFCs genéricos (XAXX010101000 / XEXX010101000) se omiten.
    /// </summary>
    public static bool EsTipoPersonaCompatibleConRfc(string? rfc, string? regimenFiscal)
    {
        if (string.IsNullOrWhiteSpace(rfc) || !TryGetRegimen(regimenFiscal, out var info) || info is null)
        {
            return true;
        }

        var normalizedRfc = rfc.Trim().ToUpperInvariant();
        if (normalizedRfc is "XAXX010101000" or "XEXX010101000")
        {
            return true;
        }

        return normalizedRfc.Length switch
        {
            12 => info.AplicaPersonaMoral,
            13 => info.AplicaPersonaFisica,
            _ => true
        };
    }
}
