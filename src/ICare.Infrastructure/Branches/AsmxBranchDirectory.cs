using System.Xml;
using System.Xml.Linq;
using System.Text;
using ICare.Application.Branches;
using ICare.Application.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ICare.Infrastructure.Branches;

public sealed class AsmxBranchDirectory : IBranchDirectory
{
    private readonly HttpClient client;
    private readonly BranchDirectoryOptions options;
    private readonly ILogger<AsmxBranchDirectory> logger;

    public AsmxBranchDirectory(HttpClient client, IOptions<BranchDirectoryOptions> options, ILogger<AsmxBranchDirectory> logger)
    {
        this.client = client;
        this.options = options.Value;
        this.logger = logger;
        client.Timeout = TimeSpan.FromSeconds(this.options.TimeoutSeconds);
        client.MaxResponseContentBufferSize = BranchXmlReader.MaxCharacters;
    }

    public async Task<BranchListResult> GetAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(options.UserName) || string.IsNullOrWhiteSpace(options.Password))
        {
            logger.LogWarning("Branch SOAP authentication is not configured. Set UserName and Password in the BranchDirectory section of appsettings.json.");
            throw new BranchDirectoryUnavailableException();
        }
        try
        {
            XNamespace soap = "http://schemas.xmlsoap.org/soap/envelope/";
            XNamespace service = "http://wsBankUltimus.service.org//";
            var envelope = new XElement(soap + "Envelope",
                new XAttribute(XNamespace.Xmlns + "soap", soap),
                new XElement(soap + "Header",
                    new XElement(service + "WsEnquiryAuthHeader",
                        new XElement(service + "UserName", options.UserName),
                        new XElement(service + "Password", options.Password))),
                new XElement(soap + "Body",
                    new XElement(service + "EnquiryGetBranchInfo",
                        new XElement(service + "pName_Value_List", "5"))));
            using var request = new HttpRequestMessage(HttpMethod.Post, options.BaseUrl.TrimEnd('/'));
            request.Headers.Add("SOAPAction", "\"http://wsBankUltimus.service.org//EnquiryGetBranchInfo\"");
            request.Content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml");
            using var response = await client.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            var xml = await response.Content.ReadAsStringAsync(cancellationToken);
            return new BranchListResult(BranchXmlReader.Parse(xml));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("The branch directory request timed out.");
            throw new BranchDirectoryUnavailableException();
        }
        catch (Exception exception) when (exception is HttpRequestException or XmlException or FormatException)
        {
            logger.LogWarning("Branch directory retrieval failed with type {FailureType}", exception.GetType().Name);
            throw new BranchDirectoryUnavailableException();
        }
    }
}
