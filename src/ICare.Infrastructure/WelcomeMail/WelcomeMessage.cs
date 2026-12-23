using System.Net;
using System.Net.Mail;
using System.Text;
using PdfSharp.Pdf.IO;

namespace ICare.Infrastructure.WelcomeMail;

public sealed class WelcomeMailOptions
{
    public string? SamplePassword { get; set; }
    public bool Enabled { get; set; }
    public string Host { get; set; } = "172.17.1.33";
    public int Port { get; set; } = 25;
    public bool EnableSsl { get; set; }
    public string Sender { get; set; } = "ibank@southeastbank.com.bd";
    public string SenderName { get; set; } = "Admin";
    public bool UseAuthentication { get; set; } = true;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string Subject { get; set; } = "Activate your Southeast Bank Internet Banking user ID";
    public int TimeoutSeconds { get; set; } = 20;
}

public static class WelcomeMessage
{
    public static MailMessage Create(WelcomeMailOptions options, MailAddress recipient, string userId, string account)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(options.SamplePassword))
            throw new InvalidDataException("Missing user ID or temporary password.");
        if (account.Length < 4 || !account.All(char.IsAsciiDigit))
            throw new ArgumentException("Invalid account number.");
        var bytes = SamplePasswordPdf.Create(userId, options.SamplePassword, account[^4..]);
        var requested = false;
        using (var input = new MemoryStream(bytes, writable: false))
        using (var document = PdfReader.Open(input, PdfDocumentOpenMode.Import, args =>
        {
            if (requested) { args.Abort = true; return; }
            requested = true;
            args.Password = account[^4..];
        }))
        {
            if (!requested || document is null || document.PageCount == 0)
                throw new InvalidDataException("Expected a protected PDF matching the selected account.");
        }
        var html = $"""
            <html><body style="font:15px/1.6 Arial,sans-serif;color:#18283f">
            <p>Dear Valued Customer,</p>
            <p>Your internet Banking User has been created.<br>
            ------------------------------<br>
            User ID: {WebUtility.HtmlEncode(userId)}<br>
            ------------------------------</p>
            <p>Please find your temporary password in the attached PDF file. <strong>To open the PDF file, please insert last 4(four) digits of your registered account number of ibank.</strong></p>
            <p>Your Internet Banking User ID is currently inactive. <strong>To activate your Internet banking User ID Please click bellow link: <a href="https://ecom.southeastbank.com.bd:8991/instapay/#/userActivation">Activation Link</a></strong></p>
            <p><strong>ibank@southeastbank.com.bd</strong></p>
            <p><strong>You are requested to:<br>
            1. Click the provided activation link. (The activation link will expire after 15 minutes).<br>
            2. Enter the following information correctly:<br>
            User ID<br>
            Registered Account Number<br>
            Registered Mobile Number<br>
            Registered E-mail Address<br>
            3. Complete OTP verification. (OTP is valid for 3 minutes only)<br>
            4. Use the temporary password for first-time login.<br>
            5. Change the temporary password immediately after successful login.<br>
            6. Keep User ID, password, and OTP confidential.<br>
            7. Avoid sharing OTP or password with anyone for security reasons.<br>
            any inconsistency please Call us at 16206</strong></p>
            <p><strong><em>For any query related to SEBL Internet Banking Service SEBL App please e-mail to ibank@southeastbank.com.bd or Call to the above phone number.</em></strong></p>
            <p><strong><em>Regards,<br>Southeast Bank PLC.</em></strong></p>
            <p>Please contact us incase of any inconsistency.</p></body></html>
            """;
        var mail = new MailMessage();
        try
        {
            mail.From = new MailAddress(options.Sender, options.SenderName);
            mail.To.Add(recipient);
            mail.Subject = options.Subject;
            mail.Body = html;
            mail.BodyEncoding = Encoding.UTF8;
            mail.IsBodyHtml = true;
            mail.Attachments.Add(new Attachment(new MemoryStream(bytes, writable: false), "SEBL User Password.pdf", "application/pdf"));
            return mail;
        }
        catch { mail.Dispose(); throw; }
    }
}
