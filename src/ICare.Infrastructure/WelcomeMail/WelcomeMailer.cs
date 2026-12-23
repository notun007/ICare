using System.Net;
using System.Net.Mail;
using ICare.Application.AuthorizationLogs;
using ICare.Infrastructure.Authentication;
using ICare.Infrastructure.Persistence.Oracle;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;

namespace ICare.Infrastructure.WelcomeMail;

public sealed class WelcomeMailer(IActivationRecipientReader recipients, IOracleProcedureExecutor procedures, LegacyPasswordVerifier decryptor,
    IOptions<WelcomeMailOptions> options, ILogger<WelcomeMailer> logger) : IWelcomeMail, IEmailPreview
{
    public async Task<string?> ReadAsync(AuthorizationLogAuthorizationCommand command, AuthorizationLogRow row,
        CancellationToken token)
    {
        if (command.FunctionId != "0633011" || row.TableName?.Trim() != "SMS_USER_PROFILE" ||
            string.IsNullOrWhiteSpace(row.TableRowid) || string.IsNullOrWhiteSpace(row.AccountNumber)) return null;
        try
        {
            var profile = await recipients.PendingAsync(command.UserId, row.TableRowid.Trim(), token);
            if (profile is null || profile.UserId != command.UserId ||
                profile.Account.Replace("-", "") != row.AccountNumber.Replace("-", "")) return null;
            var address = (await decryptor.DecryptValueAsync(profile.EncryptedEmail, token))?.Trim();
            return MailAddress.TryCreate(address, out var parsed) && parsed.Address == address ? address : null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            logger.LogWarning("Email preview unavailable for queue {QueueId} ({Type})", command.QueueId, error.GetType().Name);
            return null;
        }
    }

    public async Task<string> SendAsync(AuthorizationLogAuthorizationCommand command, AuthorizationLogRow row,
        CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.Enabled) return "Disabled";
        if (string.IsNullOrWhiteSpace(settings.SamplePassword) || string.IsNullOrWhiteSpace(settings.Host) || settings.Port is < 1 or > 65535 ||
            (settings.UseAuthentication && string.IsNullOrWhiteSpace(settings.Password)) || settings.TimeoutSeconds is < 1 or > 120)
            return "NotConfigured";
        var account = row.AccountNumber?.Replace("-", "");
        if (string.IsNullOrEmpty(account)) return "MissingAccount";
        var stage = "RecipientLookupFailed";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        try
        {
            var recipientData = await recipients.FindAsync(command, timeout.Token);
            if (recipientData is null) return "MissingRecipient";
            if (recipientData.UserId != command.UserId || account != recipientData.Account.Replace("-", ""))
                return "RecipientNotVerified";
            if (recipientData.AlreadySent) return "AlreadySent";

            stage = "EmailDecryptionFailed";
            var address = (await decryptor.DecryptValueAsync(recipientData.EncryptedEmail, timeout.Token))?.Trim();
            if (!MailAddress.TryCreate(address, out var recipient) || recipient.Address != address)
                return "InvalidAddress";

            // The client value is only a comparison. Delivery always uses the registered address.
            if (!string.Equals(address, command.ReviewedEmail, StringComparison.Ordinal)) return "ReviewRequired";
            stage = "AttachmentRejected";
            using var message = WelcomeMessage.Create(settings, recipient, command.UserId, account);
            stage = "DeliveryUnconfirmed";
            using var smtp = new SmtpClient(settings.Host, settings.Port)
            {
                EnableSsl = settings.EnableSsl,
                Credentials = settings.UseAuthentication
                    ? new NetworkCredential(string.IsNullOrWhiteSpace(settings.Username) ? settings.Sender : settings.Username, settings.Password)
                    : null,
                DeliveryMethod = SmtpDeliveryMethod.Network
            };
            timeout.Token.ThrowIfCancellationRequested();
            try
            {
                await smtp.SendMailAsync(message, timeout.Token);
            }
            catch
            {
                // A timeout means acceptance was not confirmed. Never retry the message here.
                await RecordSubmissionAsync(command, recipientData, account, message.From!.Address, accepted: false);
                throw;
            }
            stage = "AcceptedTrackingFailed";
            // SMTP acceptance cannot be undone. Finish both writes even if the browser disconnects.
            var inserted = await RecordSubmissionAsync(command, recipientData, account, message.From!.Address, accepted: true);
            using var profileTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(settings.TimeoutSeconds));
            await procedures.ExecuteAsync("IS_SECURITY.update_profile_after_email", parameters =>
            {
                parameters.Add("puser_id", OracleDbType.NVarchar2, 128).Value = command.UserId;
                parameters.Add("pis_user_creation_email_sent", OracleDbType.Decimal).Value = 1;
                parameters.Add("puser_creation_mail_sent_by", OracleDbType.Varchar2, 128).Value = command.AuthorizerId;
            }, _ => true, profileTimeout.Token);
            return inserted ? "Accepted" : "AcceptedTrackingFailed";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            // Exception text may include recipient details, credentials or PDF metadata.
            logger.LogWarning("Activation email for queue {QueueId}: {Stage} ({Type})",
                command.QueueId, stage, exception.GetType().Name);
            return stage;
        }
    }
    private async Task<bool> RecordSubmissionAsync(AuthorizationLogAuthorizationCommand command,
        ActivationRecipient profile, string account, string sender, bool accepted)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.TimeoutSeconds));
            var recorded = await procedures.ExecuteAsync("IS_SECURITY.fsp_mail_sent_status_i", parameters =>
            {
                if (profile.UserId.Length > 200 || profile.HomeBranchId?.Length > 6 || account.Length > 11 ||
                    profile.EncryptedEmail.Length > 200 || sender.Length > 200)
                    throw new InvalidDataException("Mail status exceeds the column size.");

                parameters.Add("puser_id", OracleDbType.NVarchar2, 200).Value = profile.UserId;
                parameters.Add("pbranch_id", OracleDbType.Varchar2, 6).Value = (object?)profile.HomeBranchId ?? DBNull.Value;
                parameters.Add("pacc_no", OracleDbType.Varchar2, 11).Value = account;
                parameters.Add("pemail_address", OracleDbType.Varchar2, 200).Value = profile.EncryptedEmail;
                var flag = parameters.Add("pmail_sent_flag", OracleDbType.Decimal);
                flag.Precision = 1;
                flag.Value = accepted ? 1 : 0;
                parameters.Add("ppage_name", OracleDbType.Varchar2, 200).Value = "INTERNET USER CREATION";
                parameters.Add("pfrom_email", OracleDbType.Varchar2, 200).Value = sender;
                parameters.Add("prowid", OracleDbType.Varchar2, 18).Direction = System.Data.ParameterDirection.Output;
            }, parameters => parameters["prowid"].Value?.ToString()?.Trim().Length == 18, timeout.Token);
            if (!recorded)
                logger.LogWarning("No mail status ROWID for queue {QueueId}", command.QueueId);
            return recorded;
        }
        catch (Exception error)
        {
            logger.LogWarning("Mail status insert failed for queue {QueueId} ({Type})", command.QueueId, error.GetType().Name);
            return false;
        }
    }
}
