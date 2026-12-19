using System.Xml;
using System.Xml.Linq;
using ICare.Application.Branches;

namespace ICare.Infrastructure.Branches;

public static class BranchXmlReader
{
    public const int MaxCharacters = 1_048_576;
    private static readonly XNamespace ServiceNamespace = "http://wsBankUltimus.service.org//";

    public static IReadOnlyList<BranchInfo> Parse(string xml)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxCharacters
        };
        using var input = new StringReader(xml);
        using var reader = XmlReader.Create(input, settings);
        var document = XDocument.Load(reader);
        var result = document.Root;
        XNamespace soap = "http://schemas.xmlsoap.org/soap/envelope/";
        if (result?.Name == soap + "Envelope")
        {
            var body = result.Element(soap + "Body");
            if (body?.Element(soap + "Fault") is not null)
                throw new FormatException("Branch service returned a SOAP fault.");
            result = body?.Element(ServiceNamespace + "EnquiryGetBranchInfoResponse")
                ?.Element(ServiceNamespace + "EnquiryGetBranchInfoResult");
            if (result is null || (string?)result.Attribute(XNamespace.Get("http://www.w3.org/2001/XMLSchema-instance") + "nil") is "true" or "1")
                throw new FormatException("Missing branch SOAP result.");
        }
        else if (result?.Name != ServiceNamespace + "ArrayOfAccountDetail")
            throw new FormatException("Unexpected branch response format.");

        var branches = new Dictionary<string, BranchInfo>(StringComparer.Ordinal);
        foreach (var item in result.Elements(ServiceNamespace + "AccountDetail"))
        {
            var id = ((string?)item.Element(ServiceNamespace + "BRANCH_ID"))?.Trim();
            if (string.IsNullOrWhiteSpace(id)) continue;
            if (id.Length > 128) throw new FormatException("Invalid branch identifier.");
            var name = new[] { "BRANCH_NM", "BR_NM" }
                .Select(key => ((string?)item.Element(ServiceNamespace + key))?.Trim())
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? id;
            branches.TryAdd(id, new BranchInfo(id, name));
            if (branches.Count > 5000) throw new FormatException("Branch response exceeds the supported size.");
        }
        return branches.Values.OrderBy(branch => branch.BranchId, StringComparer.Ordinal).ToArray();
    }
}
