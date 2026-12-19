using System.Net;
using System.Xml;
using System.Xml.Linq;
using ICare.Application.Branches;
using ICare.Application.Exceptions;
using ICare.Infrastructure;
using ICare.Infrastructure.Branches;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ICare.Tests;

public sealed class BranchDirectoryTests
{
    private const string Xml = """
        <ArrayOfAccountDetail xmlns="http://wsBankUltimus.service.org//">
          <AccountDetail><BRANCH_ID>0002</BRANCH_ID><BRANCH_NM> Second branch </BRANCH_NM><ACCOUNT_NUMBER>NOT-RETURNED</ACCOUNT_NUMBER></AccountDetail>
          <AccountDetail><BRANCH_ID>0001</BRANCH_ID><BRANCH_NM> </BRANCH_NM><BR_NM>বাংলা branch</BR_NM></AccountDetail>
          <AccountDetail><BRANCH_ID>0001</BRANCH_ID><BRANCH_NM>Duplicate</BRANCH_NM></AccountDetail>
          <AccountDetail><BRANCH_ID> </BRANCH_ID><BRANCH_NM>Invalid</BRANCH_NM></AccountDetail>
          <AccountDetail><BRANCH_ID>0003</BRANCH_ID></AccountDetail>
        </ArrayOfAccountDetail>
        """;

    [Fact]
    public async Task Posts_soap_with_authentication_and_parameter_five_and_only_returns_branch_fields()
    {
        Uri? requested = null;
        HttpMethod? method = null;
        string? requestXml = null;
        string? action = null;
        string? contentType = null;
        using var client = new HttpClient(new FakeHandler(async (request, token) =>
        {
            requested = request.RequestUri; method = request.Method;
            requestXml = await request.Content!.ReadAsStringAsync(token);
            action = request.Headers.GetValues("SOAPAction").Single();
            contentType = request.Content.Headers.ContentType!.ToString();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(SoapResponse(Xml)) };
        }));
        var result = await Create(client).GetAsync(default);
        Assert.Equal("http://dcvtibank/wsBankUltimusSpark.Service/wsEnquiry.asmx", requested!.AbsoluteUri);
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("\"http://wsBankUltimus.service.org//EnquiryGetBranchInfo\"", action);
        Assert.Equal("text/xml; charset=utf-8", contentType);
        XNamespace soap = "http://schemas.xmlsoap.org/soap/envelope/";
        XNamespace service = "http://wsBankUltimus.service.org//";
        var envelope = XDocument.Parse(requestXml!).Root!;
        Assert.Equal(soap + "Envelope", envelope.Name);
        var auth = envelope.Element(soap + "Header")!.Element(service + "WsEnquiryAuthHeader")!;
        Assert.Equal("test<&user", (string?)auth.Element(service + "UserName"));
        Assert.Equal("test<&password", (string?)auth.Element(service + "Password"));
        Assert.Equal("5", (string?)envelope.Element(soap + "Body")!
            .Element(service + "EnquiryGetBranchInfo")!.Element(service + "pName_Value_List"));
        Assert.False(result.IsSampleData);
        Assert.Equal(new[] { new BranchInfo("0001", "বাংলা branch"), new BranchInfo("0002", "Second branch"), new BranchInfo("0003", "0003") }, result.Items);
        Assert.Equal(2, typeof(BranchInfo).GetProperties().Length);
    }

    [Theory]
    [InlineData("<html><body>Login required</body></html>")]
    [InlineData("<ArrayOfAccountDetail>")]
    [InlineData("<ArrayOfAccountDetail />")]
    [InlineData("<!DOCTYPE x [<!ENTITY e SYSTEM 'file:///private'>]><ArrayOfAccountDetail xmlns='http://wsBankUltimus.service.org//'> &e; </ArrayOfAccountDetail>")]
    public async Task Invalid_xml_dtd_and_unexpected_responses_are_sanitized(string xml)
    {
        using var client = new HttpClient(new FakeHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(xml) })));
        var exception = await Assert.ThrowsAsync<BranchDirectoryUnavailableException>(() => Create(client).GetAsync(default));
        Assert.Equal("The branch directory is unavailable.", exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Redirect)]
    public async Task Unsuccessful_service_response_is_not_returned_as_branch_data(HttpStatusCode status)
    {
        using var client = new HttpClient(new FakeHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(status) { Content = new StringContent("PRIVATE SERVICE RESPONSE") })));
        await Assert.ThrowsAsync<BranchDirectoryUnavailableException>(() => Create(client).GetAsync(default));
    }

    [Fact]
    public async Task Response_size_is_bounded()
    {
        using var client = new HttpClient(new FakeHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new string('x', BranchXmlReader.MaxCharacters + 1)) })));
        await Assert.ThrowsAsync<BranchDirectoryUnavailableException>(() => Create(client).GetAsync(default));
    }

    [Fact]
    public async Task Timeout_is_sanitized_and_caller_cancellation_is_preserved()
    {
        using var client = new HttpClient(new FakeHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        var directory = Create(client, timeoutSeconds: 1);
        await Assert.ThrowsAsync<BranchDirectoryUnavailableException>(() => directory.GetAsync(default));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => directory.GetAsync(cancellation.Token));
    }

    [Fact]
    public void Empty_service_list_is_a_valid_empty_result()
    {
        Assert.Empty(BranchXmlReader.Parse("<ArrayOfAccountDetail xmlns='http://wsBankUltimus.service.org//' />"));
        Assert.Empty(BranchXmlReader.Parse(SoapResponse("<ArrayOfAccountDetail xmlns='http://wsBankUltimus.service.org//' />")));
    }

    [Theory]
    [InlineData("<soap:Fault><faultcode>soap:Server</faultcode><faultstring>PRIVATE AUTH FAILURE</faultstring></soap:Fault>")]
    [InlineData("<EnquiryGetBranchInfoResponse xmlns='http://wsBankUltimus.service.org//' />")]
    [InlineData("<EnquiryGetBranchInfoResponse xmlns='wrong'><EnquiryGetBranchInfoResult /></EnquiryGetBranchInfoResponse>")]
    [InlineData("<EnquiryGetBranchInfoResponse xmlns='http://wsBankUltimus.service.org//'><EnquiryGetBranchInfoResult xmlns:xsi='http://www.w3.org/2001/XMLSchema-instance' xsi:nil='true' /></EnquiryGetBranchInfoResponse>")]
    public async Task Soap_faults_and_missing_results_are_sanitized(string body)
    {
        var xml = "<soap:Envelope xmlns:soap='http://schemas.xmlsoap.org/soap/envelope/'><soap:Body>" + body + "</soap:Body></soap:Envelope>";
        using var client = new HttpClient(new FakeHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(xml) })));
        var exception = await Assert.ThrowsAsync<BranchDirectoryUnavailableException>(() => Create(client).GetAsync(default));
        Assert.Equal("The branch directory is unavailable.", exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Theory]
    [InlineData("", "password")]
    [InlineData("username", "")]
    public async Task Missing_soap_credentials_do_not_send_a_request(string userName, string password)
    {
        using var client = new HttpClient(new FakeHandler((_, _) => throw new InvalidOperationException("Must not send.")));
        var directory = new AsmxBranchDirectory(client,
            Options.Create(new BranchDirectoryOptions { UserName = userName, Password = password }),
            NullLogger<AsmxBranchDirectory>.Instance);
        await Assert.ThrowsAsync<BranchDirectoryUnavailableException>(() => directory.GetAsync(default));
    }

    [Fact]
    public void Parser_enforces_xml_character_limit()
    {
        Assert.Throws<XmlException>(() => BranchXmlReader.Parse("<ArrayOfAccountDetail xmlns='http://wsBankUltimus.service.org//'>" + new string(' ', BranchXmlReader.MaxCharacters) + "</ArrayOfAccountDetail>"));
    }

    [Fact]
    public async Task Application_query_forwards_cancellation_and_sample_mode_is_explicit()
    {
        var repository = new RecordingDirectory();
        using var cancellation = new CancellationTokenSource();
        var result = await new GetBranches(repository).ExecuteAsync(cancellation.Token);
        Assert.Equal(cancellation.Token, repository.Token);
        Assert.Empty(result.Items);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new GetBranches(repository).ExecuteAsync(cancellation.Token));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["BranchDirectory:UseSampleData"] = "true" }).Build();
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddInfrastructure(configuration));
        using var provider = new ServiceCollection().AddLogging().AddInfrastructure(configuration, allowSampleData: true).BuildServiceProvider();
        using var scope = provider.CreateScope();
        var sample = await scope.ServiceProvider.GetRequiredService<IBranchDirectory>().GetAsync(default);
        Assert.True(sample.IsSampleData);
        Assert.Contains(sample.Items, branch => branch.BranchId == "0001");
    }

    [Theory]
    [InlineData("BranchDirectory:BaseUrl", "file:///private")]
    [InlineData("BranchDirectory:BaseUrl", "http://host/service?unexpected=1")]
    [InlineData("BranchDirectory:TimeoutSeconds", "0")]
    [InlineData("BranchDirectory:TimeoutSeconds", "121")]
    public void Invalid_service_settings_are_rejected(string key, string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { [key] = value }).Build();
        using var provider = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();
        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<BranchDirectoryOptions>>().Value);
    }

    private static AsmxBranchDirectory Create(HttpClient client, int timeoutSeconds = 15) => new(client,
        Options.Create(new BranchDirectoryOptions { TimeoutSeconds = timeoutSeconds, UserName = "test<&user", Password = "test<&password" }), NullLogger<AsmxBranchDirectory>.Instance);

    private static string SoapResponse(string arrayXml)
    {
        XNamespace soap = "http://schemas.xmlsoap.org/soap/envelope/";
        XNamespace service = "http://wsBankUltimus.service.org//";
        return new XElement(soap + "Envelope", new XElement(soap + "Body",
            new XElement(service + "EnquiryGetBranchInfoResponse",
                new XElement(service + "EnquiryGetBranchInfoResult", XElement.Parse(arrayXml).Elements())))).ToString();
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => response(request, cancellationToken);
    }
    private sealed class RecordingDirectory : IBranchDirectory
    {
        public CancellationToken Token { get; private set; }
        public Task<BranchListResult> GetAsync(CancellationToken cancellationToken) { Token = cancellationToken; return Task.FromResult(new BranchListResult([])); }
    }
}
