using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Infrastructure.Sat;

/// <summary>
/// Cliente SOAP 1.1 resiliente para consultar el estatus de un CFDI ante el servicio público
/// oficial del SAT (<c>ConsultaCFDIService.svc</c>). Utiliza <see cref="HttpClient"/> gestionado
/// con Polly (<c>Microsoft.Extensions.Http.Resilience</c>) y parseo XML anti-XXE obligatorio.
/// </summary>
public sealed class SatConsultaSoapClient(
    HttpClient httpClient,
    SatConsultaOptions options,
    ILogger<SatConsultaSoapClient> logger) : ISatConsultaClient
{
    private static readonly XNamespace SoapNs = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace TempUriNs = "http://tempuri.org/";
    private static readonly XNamespace AcuseNs = "http://schemas.datacontract.org/2004/07/Sat.Cfdi.Negocio.ConsultaCfdi.Servicio";
    private static readonly XNamespace XsiNs = "http://www.w3.org/2001/XMLSchema-instance";

    private const long MaxResponseCharacters = 1_000_000;

    public async Task<EstatusSatResultado> ConsultarEstatusAsync(
        string uuid,
        string rfcEmisor,
        string rfcReceptor,
        decimal total,
        string expresionImpresa,
        CancellationToken cancellationToken = default)
    {
        var consultaUtc = DateTimeOffset.UtcNow;
        var soapEnvelopeXml = BuildSoapEnvelope(expresionImpresa);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.EndpointUrl)
            {
                Content = new StringContent(soapEnvelopeXml, Encoding.UTF8, "text/xml")
            };
            request.Headers.TryAddWithoutValidation("SOAPAction", options.SoapAction);

            logger.LogInformation(
                "Consultando estatus SAT SOAP para UUID {Uuid} en {Endpoint}",
                uuid,
                options.EndpointUrl);

            using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var responseXml = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "El servicio SOAP del SAT respondió HTTP {StatusCode} para UUID {Uuid}.",
                    (int)response.StatusCode,
                    uuid);

                return CreateErrorResult(
                    uuid,
                    rfcEmisor,
                    rfcReceptor,
                    total,
                    expresionImpresa,
                    $"El servicio SOAP del SAT devolvió HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).",
                    consultaUtc);
            }

            return ParseSoapResponse(
                responseXml,
                uuid,
                rfcEmisor,
                rfcReceptor,
                total,
                expresionImpresa,
                consultaUtc);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Fallo resiliente al consultar estatus SAT para UUID {Uuid}: {Message}",
                uuid,
                ex.Message);

            return CreateErrorResult(
                uuid,
                rfcEmisor,
                rfcReceptor,
                total,
                expresionImpresa,
                $"No fue posible completar la consulta al servicio SOAP del SAT: {ex.Message}",
                consultaUtc);
        }
    }

    public static string BuildSoapEnvelope(string expresionImpresa)
    {
        var envelope = new XElement(
            SoapNs + "Envelope",
            new XAttribute(XNamespace.Xmlns + "s", SoapNs.NamespaceName),
            new XElement(
                SoapNs + "Body",
                new XElement(
                    TempUriNs + "Consulta",
                    new XElement(TempUriNs + "expresionImpresa", expresionImpresa))));

        return envelope.ToString(SaveOptions.DisableFormatting);
    }

    public static EstatusSatResultado ParseSoapResponse(
        string responseXml,
        string uuid,
        string rfcEmisor,
        string rfcReceptor,
        decimal total,
        string expresionImpresa,
        DateTimeOffset consultaUtc)
    {
        if (string.IsNullOrWhiteSpace(responseXml))
        {
            return CreateErrorResult(
                uuid,
                rfcEmisor,
                rfcReceptor,
                total,
                expresionImpresa,
                "El servicio SOAP del SAT devolvió una respuesta vacía.",
                consultaUtc);
        }

        XDocument document;
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
                IgnoreWhitespace = true,
                MaxCharactersFromEntities = 0,
                MaxCharactersInDocument = MaxResponseCharacters
            };

            using var stringReader = new StringReader(responseXml);
            using var xmlReader = XmlReader.Create(stringReader, settings);
            document = XDocument.Load(xmlReader, LoadOptions.None);
        }
        catch (XmlException ex)
        {
            var isDtd = ex.Message.Contains("DTD", StringComparison.OrdinalIgnoreCase);
            var msg = isDtd
                ? $"XXE_DTD_PROHIBIDO: La respuesta XML contiene DTD prohibido ({ex.Message})."
                : $"Respuesta XML inválida del servicio SOAP del SAT: {ex.Message}";

            return CreateErrorResult(
                uuid,
                rfcEmisor,
                rfcReceptor,
                total,
                expresionImpresa,
                msg,
                consultaUtc);
        }

        var fault = document.Descendants().FirstOrDefault(
            static el => string.Equals(el.Name.LocalName, "Fault", StringComparison.Ordinal));
        if (fault is not null)
        {
            var faultString = fault.Elements()
                .FirstOrDefault(static el => string.Equals(el.Name.LocalName, "faultstring", StringComparison.OrdinalIgnoreCase))
                ?.Value.Trim();

            return CreateErrorResult(
                uuid,
                rfcEmisor,
                rfcReceptor,
                total,
                expresionImpresa,
                $"SOAP Fault del SAT: {faultString ?? "Error SOAP sin detalle."}",
                consultaUtc);
        }

        var consultaResult = document.Descendants(TempUriNs + "ConsultaResult").FirstOrDefault()
            ?? document.Descendants().FirstOrDefault(
                static el => string.Equals(el.Name.LocalName, "ConsultaResult", StringComparison.Ordinal));

        if (consultaResult is null)
        {
            return CreateErrorResult(
                uuid,
                rfcEmisor,
                rfcReceptor,
                total,
                expresionImpresa,
                "La respuesta SOAP del SAT no contiene el nodo ConsultaResult.",
                consultaUtc);
        }

        var codigoEstatus = ReadNullableField(consultaResult, "CodigoEstatus");
        var estado = ReadNullableField(consultaResult, "Estado") ?? "Desconocido";
        var esCancelable = ReadNullableField(consultaResult, "EsCancelable");
        var estatusCancelacion = ReadNullableField(consultaResult, "EstatusCancelacion");
        var validacionEfos = ReadNullableField(consultaResult, "ValidacionEFOS");

        var esVigente = string.Equals(estado, "Vigente", StringComparison.OrdinalIgnoreCase);
        var esCancelado = string.Equals(estado, "Cancelado", StringComparison.OrdinalIgnoreCase);

        return new EstatusSatResultado(
            Uuid: uuid,
            RfcEmisor: rfcEmisor,
            RfcReceptor: rfcReceptor,
            Total: total,
            ExpresionImpresa: expresionImpresa,
            CodigoEstatus: codigoEstatus,
            Estado: estado,
            EsCancelable: esCancelable,
            EstatusCancelacion: estatusCancelacion,
            ValidacionEfos: validacionEfos,
            InterpretacionEfos: InterpretarCodigoEfos(validacionEfos),
            EsVigente: esVigente,
            EsCancelado: esCancelado,
            ConsultaExitosa: true,
            MensajeError: null,
            FechaConsultaUtc: consultaUtc);
    }

    public static string? InterpretarCodigoEfos(string? codigoEfos)
    {
        if (string.IsNullOrWhiteSpace(codigoEfos))
        {
            return null;
        }

        return codigoEfos.Trim() switch
        {
            "200" or "201" => "Emisor no listado en Art. 69-B (EFOS).",
            "100" => "ALERTA EFOS (Art. 69-B): Emisor incluido en listado de contribuyentes con operaciones presuntamente inexistentes.",
            "101" => "ALERTA EFOS (Art. 69-B): Emisor y tercero incluidos en listado EFOS.",
            "102" or "103" => "ALERTA EFOS (Art. 69-B): Tercero incluido en listado EFOS.",
            "104" => "ALERTA CRÍTICA EFOS (Art. 69-B): Emisor en listado definitivo de EFOS.",
            var otro => $"Código ValidacionEFOS='{otro}' devuelto por el SAT; verificar en lista oficial Art. 69-B."
        };
    }

    private static string? ReadNullableField(XElement parent, string localName)
    {
        var element = parent.Element(AcuseNs + localName)
            ?? parent.Elements().FirstOrDefault(
                el => string.Equals(el.Name.LocalName, localName, StringComparison.Ordinal));

        if (element is null)
        {
            return null;
        }

        var nilAttr = element.Attribute(XsiNs + "nil");
        if (nilAttr is not null && string.Equals(nilAttr.Value, "true", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var value = element.Value.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static EstatusSatResultado CreateErrorResult(
        string uuid,
        string rfcEmisor,
        string rfcReceptor,
        decimal total,
        string expresionImpresa,
        string mensajeError,
        DateTimeOffset consultaUtc) =>
        new(
            Uuid: uuid,
            RfcEmisor: rfcEmisor,
            RfcReceptor: rfcReceptor,
            Total: total,
            ExpresionImpresa: expresionImpresa,
            CodigoEstatus: null,
            Estado: "Error",
            EsCancelable: null,
            EstatusCancelacion: null,
            ValidacionEfos: null,
            InterpretacionEfos: null,
            EsVigente: false,
            EsCancelado: false,
            ConsultaExitosa: false,
            MensajeError: mensajeError,
            FechaConsultaUtc: consultaUtc);
}
