# Internet Banking activation email (0633011)

The API re-reads the pending selection from the existing grid procedure. After the authorization decision and primary log verification, it decrypts the registered email with the existing decryption service. It submits one HTML message and a newly generated protected PDF per eligible row. The API checks the registered address against the address reviewed in the grid. After the email attempt, the API grants ALL_TRX even if email failed. A failed profile decision or verification skips email and role processing for that row only. The batch continues with the next selected record.

## Oracle

No Oracle objects need to change. After verified profile authorization, the API checks the original queue and sent flag with a bound SELECT. It then calls IS_SECURITY.fsp_sms_user_profile_gk with the selected user ID for EMAIL_ADDRESS and ACC_NO. It accepts exactly one authorized matching profile. The existing API account needs SELECT access to SMS_USER_PROFILE and IS_SMS_NFT_AUTHORZ_LOG, plus execute access to IS_SECURITY.fsp_sms_user_profile_gk, IS_SECURITY.fsp_mail_sent_status_i and IS_SECURITY.update_profile_after_email. The grid cursor and procedure are unchanged.

## Token registration

After verification of a 0633011 row, the API starts TOKEN_ADMIN.reg_user alongside the email workflow. It checks the authorized profile, account and original queue, uses the customer and optional group from SMS_USER_PROFILE, and decrypts MOB_NUMBER and EMAIL_ADDRESS. The secondary phone is null. The procedure sets ACTIVE_FLAG to 1. Only out_result = 1 confirms registration. The result is returned in tokenStatus and does not change role-grant processing. Check an unconfirmed registration in the target database before any retry.

Set ConnectionStrings:TokenOracle and TokenRegistration:Enabled in the target environment's secret store. Registration defaults to disabled. No fallback to the profile connection is used.

## Settings

Non-secret defaults are in the WelcomeMail section of the API's appsettings.json. Use environment variables with the WelcomeMail__ prefix or .NET User Secrets for local overrides. Keep credentials outside source control. In Visual Studio, open Manage User Secrets on ICare.Api and merge the following keys into the existing JSON, replacing the placeholders privately.

```json
{
  "WelcomeMail:Username": "<SMTP user name>",
  "WelcomeMail:Password": "<rotated SMTP password>",
  "WelcomeMail:Enabled": false
}
```

The configured relay uses WelcomeMail:UseAuthentication=false, so no SMTP credentials are sent or required. To use authenticated SMTP, set UseAuthentication=true and provide the protected password. The SMTP login can differ from Sender. Host, Port, EnableSsl, Sender, SenderName, Subject and TimeoutSeconds are configurable. Port 25 with EnableSsl false does not encrypt SMTP traffic. Confirm transport protection with the mail administrator before enabling live delivery.

Development uses WelcomeMail:SamplePassword for the PDF contents only. The application creates each attachment in memory using the selected user ID and the last four digits of the verified account as the opening password. No file mapping is needed. Outside Development, delivery returns NotConfigured until the password generation procedure is integrated.

Restart the API serving the grid after configuration or code changes. The Angular proxy on port 4200 targets the development API on 5100 independently of IIS Express.

## Results

For each SMTP send attempt the API calls IS_SECURITY.fsp_mail_sent_status_i once with the profile user, home branch, account (up to 11 digits), encrypted profile email, flag 1 for SMTP acceptance or 0 for a failed or unconfirmed attempt, page INTERNET USER CREATION and actual sender. Skipped messages create no attempt record. The API checks the returned ROWID and updates the profile sent flag only after SMTP acceptance. A timeout can leave delivery uncertain even with flag 0. AcceptedTrackingFailed means either write was unconfirmed. Reconcile both records before retrying any tracking work. Accepted means SMTP submission succeeded and both tracking calls completed. Inbox delivery is unconfirmed. AlreadySent skips a previously recorded submission. An interrupted SMTP session or failed tracking update requires reconciliation against relay logs before resending. The sent flag is not an atomic lock across simultaneous requests. Do not resubmit a successful authorization to resend mail.
