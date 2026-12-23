using System.Net.Mail;
using ICare.Infrastructure.WelcomeMail;


namespace ICare.Tests;

public sealed class WelcomeMessageTests
{
    [Theory]
    [InlineData("test122", "987654321000123", "0123")]
    [InlineData("test124", "12345679876", "9876")]
    [InlineData("another.user", "00001234", "1234")]
    public void Sample_uses_selected_user_and_account(string user, string account, string password)
    {
        var recipient = new MailAddress(user + "@example.invalid");
        var settings = new WelcomeMailOptions();
        Assert.Throws<InvalidDataException>(() => WelcomeMessage.Create(settings, recipient, user, account));
        settings.SamplePassword = "1234";
        using var message = WelcomeMessage.Create(settings, recipient, user, account);
        Assert.Equal(recipient, Assert.Single(message.To));
        Assert.Contains(user, message.Body);
        Assert.DoesNotContain("1234", message.Body);
        var stream = Assert.Single(message.Attachments).ContentStream;
        using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(stream, password, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.Equal(1, pdf.PageCount);
    }
    [Theory]
    [InlineData("123")]
    [InlineData("abc1234")]
    public void Rejects_invalid_account(string account)
    {
        var settings = new WelcomeMailOptions { SamplePassword = "1234" };
        Assert.Throws<ArgumentException>(() => WelcomeMessage.Create(settings, new MailAddress("test@example.invalid"), "any.user", account));
    }
}
