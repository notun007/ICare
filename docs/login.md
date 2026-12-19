# Login API and Oracle user profile lookup

POST `/api/auth/login` receives JSON `userId` and `password` and requires request header `X-ICare-Request: 1`. The Angular form sends this header automatically. User Id is required, trimmed, case-preserved and limited to 200 characters. Password is required, never trimmed and limited to 256 characters. Request bodies are limited to 8 KiB.

The repository executes the existing procedure `is_security.fsp_sms_user_profile_gk` with exactly:

| Parameter | Oracle type | Direction | Value |
| --- | --- | --- | --- |
| puser_id | NVARCHAR2, size 200 | IN | Entered User Id |
| presult_set_cur | SYS_REFCURSOR | OUT | Result cursor |

The entered password is not passed to Oracle. No database objects, migrations, direct table queries or runtime parameter discovery are introduced. The existing `ConnectionStrings:Oracle` configuration and stored-procedure executor are used, with cancellation and command timeout propagation.

The mapper reads USER_ID, USER_NM, HOME_BRANCH_ID, AUTHENTICATION_TYPE_ID, PASSWORD_STRING, USER_STATUS_ACTIVE_FLAG, USER_PROFILE_CLOSED_FLAG and FORCE_PASSWORD_CHANGED_FLAG. PASSWORD_STRING remains server-side and is excluded from JSON serialization. Security-question answers, account/contact details, role flags and the remaining unrelated cursor columns are not returned or stored in the session. Zero rows represents an unknown user; multiple rows fail with a sanitized data-access error.

## Current stage: Development profile login

The user requested that finding the user profile open Home while password verification is deferred. In `appsettings.Development.json`, `Login:AllowProfileLookupLogin` is now true. With the Development environment, an active, open profile with an exact matching User Id produces HTTP 200 and a profile-preview session; Angular then redirects to Home. The entered password is still required by the request contract, but is not verified in this mode. Password-change flags do not block this Development preview. Missing, inactive, closed or mismatched profiles still do not grant a session.

Responses and session restoration include `isProfilePreview: true`, and the workspace header labels these sessions **Profile preview**. The cookie carries an authentication-method claim distinguishing profile preview from password-verified login. Setting this option outside Development causes startup to fail; the API's authorization policy also rejects preview-session claims outside the explicitly enabled Development mode. Set the option false and restart to disable it.

## Password verification pending

The user explicitly deferred password verification to the next instruction. Outside the Development profile-login mode, `IUserPasswordVerifier` remains the integration point. Its registered `UnconfiguredUserPasswordVerifier` throws `LoginUnavailableException` after the lookup, producing HTTP 503 with title `Login is unavailable.` and a server configuration warning. No real password format, decryption or hashing scheme has been assumed. This also returns 503 for unknown users while verification is unconfigured.

After the established verifier is supplied, implement/register it in Infrastructure. It must handle the bank's authentication types and password/account policies, including any external directory/MFA requirements. The application already rejects invalid verification, unknown users, mismatched IDs, inactive profiles and closed profiles. Profiles requiring a password change remain blocked until that flow is implemented. These checks do not substitute for the existing bank security policy or its failed-attempt tracking.

## Session flow prepared for verified login

On success, the controller returns `userId`, `userName`, `homeBranchId` and `isProfilePreview` and issues a non-persistent HttpOnly `ICare.Session` cookie, SameSite=Strict, expiring after 20 minutes without sliding renewal. Production cookies require HTTPS and password-verified sessions. Framework cookie authentication performs cookie protection; no custom cryptography is introduced. Deployments spanning multiple API instances must share the established ASP.NET Data Protection configuration.

GET `/api/auth/session` reads the authenticated session. POST `/api/auth/logout` with `X-ICare-Request: 1` clears it. Cookie authentication returns HTTP 401/403 instead of browser redirects. API controllers require authentication, except health, login and logout. `/api/health` stays accessible for diagnostics. Feature endpoints now return 401 until real login is enabled. CORS remains restricted to the existing Angular development origins; the Angular proxy uses same-origin requests. Do not enable credentialed CORS for untrusted origins; cross-site HTML forms cannot set the required custom header.

Angular no longer accepts demo/demo123 or a browser-storage session marker. It posts the two input fields to the API and navigates to Home only after HTTP 200. Refresh checks the server session. Password is cleared from the form after submission and is not persisted. HTTP 401 shows a generic invalid-credentials message; HTTP 503 shows a configuration/dependency message without server error details. Login and session checks have request timeouts. Logout failures leave the current view open with a retry message rather than claiming the server session was removed.

## Validation

Backend unit tests construct Oracle commands using closed connections to check the procedure name and exact parameter bindings, map representative cursor values/null flags, verify the password stays out of responses and session claims, validate request limits/cancellation, reject invalid accounts and prove an unconfigured verifier cannot sign anyone in. Angular tests verify POST payloads, error states, navigation only after server success, session restoration and server logout. Production Angular build passes. Live Oracle login queries were not executed on this machine.

An isolated API smoke test returned 200 for health, 401 for anonymous session/branch/log requests, and 400 for invalid login payloads or missing application headers, without invoking Oracle. The temporary API was stopped after verification. This sandbox identity could not access the existing Windows-protected ASP.NET Data Protection key ring; real session-cookie issuance must be verified under the intended target service identity and its key-store permissions. Existing keys were not changed or decrypted by application code.
