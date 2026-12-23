using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using ICare.Application.AuthorizationLogs;
using ICare.Infrastructure.Authentication;
using ICare.Infrastructure.Persistence.Oracle;
using ICare.Infrastructure.WelcomeMail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;


namespace ICare.Tests;

public sealed class ActivationDeliveryTests
{
    [Theory]
    [InlineData("success", "Accepted")]
    [InlineData("rejected", "DeliveryUnconfirmed")]
    [InlineData("missing", "AcceptedTrackingFailed")]
    [InlineData("error", "AcceptedTrackingFailed")]
    public async Task Grid_recipient_is_decrypted_and_submitted_to_local_relay_before_tracking(string mode, string expected)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var options = new WelcomeMailOptions
        {
            Enabled = true, Host = "127.0.0.1", Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            Sender = "sender@example.invalid", SenderName = "Test", Subject = "Activation test",
            UseAuthentication = false, SamplePassword = "1234"
        };
        using var client = new HttpClient(new FakeDecryptService());
        var decryptor = new LegacyPasswordVerifier(client, Options.Create(new PasswordDecryptionOptions
        {
            BaseUrl = "https://example.invalid/", ServiceUserId = "fake", ServicePassword = "fake"
        }), NullLogger<LegacyPasswordVerifier>.Instance);
        var tracking = new Tracking(mode);
        var recipients = new Recipients();
        var mailer = new WelcomeMailer(recipients, tracking, decryptor, Options.Create(options), NullLogger<WelcomeMailer>.Instance);
        var command = new AuthorizationLogAuthorizationCommand("0633011", "0031", "queue", "test13", "checker", "customer@example.invalid");
        var row = new AuthorizationLogRow { AccountNumber = "0000123" };
        Assert.Equal("MissingRecipient", await mailer.SendAsync(command, row, timeout.Token));
        recipients.Result = new("test13", "0000123", "synthetic-ciphertext", true);
        Assert.Equal("AlreadySent", await mailer.SendAsync(command, row, timeout.Token));
        recipients.Result = new("test13", "0000123", "synthetic-ciphertext", false) { HomeBranchId = "0027" };
        Assert.Equal("RecipientNotVerified", await mailer.SendAsync(command, row with { AccountNumber = "9999" }, timeout.Token));
        Assert.False(tracking.Recorded);
        options.UseAuthentication = true;
        Assert.Equal("NotConfigured", await mailer.SendAsync(command, row, timeout.Token));
        options.UseAuthentication = false;
        Assert.Equal("customer@example.invalid", await mailer.ReadAsync(command,
            row with { TableName = "SMS_USER_PROFILE", TableRowid = "row" }, timeout.Token));
        Assert.Equal("ReviewRequired", await mailer.SendAsync(command with { ReviewedEmail = "changed@example.invalid" }, row, timeout.Token));
        Assert.False(tracking.Recorded);
        Assert.Equal(0, tracking.Inserts);
        var relay = ReceiveAsync(listener, timeout.Token, mode == "rejected");
        Assert.Equal(expected, await mailer.SendAsync(command, row, timeout.Token));
        Assert.Equal(1, tracking.Inserts);
        var message = await relay;
        Assert.Contains("Subject: Activation test", message);
        Assert.Contains("application/pdf", message);
        Assert.Equal(mode != "rejected", tracking.Recorded);
    }

    private static async Task<string> ReceiveAsync(TcpListener listener, CancellationToken ct, bool reject)
    {
        using var connection = await listener.AcceptTcpClientAsync(ct);
        var stream = connection.GetStream();
        using var input = new StreamReader(stream);
        using var output = new StreamWriter(stream) { NewLine = "\r\n", AutoFlush = true };
        await output.WriteLineAsync("220 localhost");
        Assert.StartsWith("EHLO", await input.ReadLineAsync(ct));
        await output.WriteLineAsync("250 localhost");
        Assert.Contains("sender@example.invalid", await input.ReadLineAsync(ct));
        await output.WriteLineAsync("250 OK");
        Assert.Contains("customer@example.invalid", await input.ReadLineAsync(ct));
        await output.WriteLineAsync("250 OK");
        Assert.Equal("DATA", await input.ReadLineAsync(ct));
        await output.WriteLineAsync("354 Send message");
        var lines = new List<string>();
        while (await input.ReadLineAsync(ct) is { } line && line != ".") lines.Add(line);
        await output.WriteLineAsync(reject ? "550 Rejected" : "250 Accepted");
        return string.Join("\n", lines);
    }

    private sealed class FakeDecryptService : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Content = request.RequestUri!.AbsolutePath == "/api/auth/login"
                ? JsonContent.Create(new { accessToken = "fake", tokenType = "Bearer", expiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(2) })
                : JsonContent.Create(new { plainText = "customer@example.invalid" });
            return Task.FromResult(response);
        }
    }

    private sealed class Recipients : IActivationRecipientReader
    {
        public ActivationRecipient? Result { get; set; }
        public Task<ActivationRecipient?> PendingAsync(string userId, string tableRowId, CancellationToken token) => Task.FromResult(Result);
        public Task<ActivationRecipient?> FindAsync(AuthorizationLogAuthorizationCommand command, CancellationToken token)
        {
            Assert.Equal("queue", command.QueueId);
            Assert.Equal("test13", command.UserId);
            return Task.FromResult(Result);
        }
    }

    private sealed class Tracking(string mode) : IOracleProcedureExecutor
    {
        public int Inserts { get; private set; }
        public bool Recorded { get; private set; }
        public Task<T> ExecuteAsync<T>(string procedureName, Action<OracleParameterCollection>? bindParameters,
            Func<OracleParameterCollection, T> mapOutput, CancellationToken cancellationToken = default)
        {
            using var cmd = new OracleCommand();
            bindParameters!(cmd.Parameters);
            Assert.Equal("test13", cmd.Parameters["puser_id"].Value);
            if (procedureName == "IS_SECURITY.fsp_mail_sent_status_i")
            {
                var p = cmd.Parameters;
                Assert.Equal(8, p.Count);
                Assert.Equal("0027", p["pbranch_id"].Value);
                Assert.Equal("0000123", p["pacc_no"].Value);
                Assert.Equal("synthetic-ciphertext", p["pemail_address"].Value);
                Assert.Equal(mode == "rejected" ? 0 : 1, p["pmail_sent_flag"].Value);
                Assert.Equal("INTERNET USER CREATION", p["ppage_name"].Value);
                Assert.Equal("sender@example.invalid", p["pfrom_email"].Value);
                Assert.Equal(System.Data.ParameterDirection.Output, p["prowid"].Direction);
                Inserts++;
                if (mode == "error") throw new InvalidOperationException();
                p["prowid"].Value = mode == "missing" ? DBNull.Value : "AAABBBCCCDDDEEEFFF";
                return Task.FromResult(mapOutput(p));
            }
            Assert.Equal(1, Inserts);
            Assert.Equal("IS_SECURITY.update_profile_after_email", procedureName);
            Assert.Equal("checker", cmd.Parameters["puser_creation_mail_sent_by"].Value);
            Assert.Equal(1, cmd.Parameters["pis_user_creation_email_sent"].Value);
            Recorded = true;
            return Task.FromResult(mapOutput(cmd.Parameters));
        }
    }
}
