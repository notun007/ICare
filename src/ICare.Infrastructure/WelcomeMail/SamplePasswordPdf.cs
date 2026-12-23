using System.Security.Cryptography;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace ICare.Infrastructure.WelcomeMail;

internal static class SamplePasswordPdf
{
    static SamplePasswordPdf() => GlobalFontSettings.UseWindowsFontsUnderWindows = true;

    public static byte[] Create(string userId, string temporaryPassword, string openingPassword)
    {
        using var document = new PdfDocument();
        var page = document.AddPage();
        page.Width = XUnit.FromPoint(400);
        page.Height = XUnit.FromPoint(168);
        using (var canvas = XGraphics.FromPdfPage(page))
        {
            var font = new XFont("Courier New", 14);
            var rule = new XPen(XColors.DarkSlateGray, 1) { DashStyle = XDashStyle.Dash };
            canvas.DrawLine(rule, 40, 40, 360, 40);
            canvas.DrawString($"User ID   : {userId}", font, XBrushes.Black, 48, 76);
            canvas.DrawString($"Password  : {temporaryPassword}", font, XBrushes.Black, 48, 105);
            canvas.DrawLine(rule, 40, 128, 360, 128);
        }
        document.SecurityHandler.SetEncryptionToV5();
        document.SecuritySettings.OwnerPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        document.SecuritySettings.UserPassword = openingPassword;
        using var output = new MemoryStream();
        document.Save(output, false);
        return output.ToArray();
    }
}

