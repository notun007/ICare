# Login API and Oracle user profile lookup

POST `/api/auth/login` receives JSON `userId` and `password` and requires request header `X-ICare-Request: 1`. The Angular form sends this header automatically. User Id is required, trimmed, case-preserved and limited to 200 characters. Password is required, never trimmed and limited to 256 characters. Request bodies are limited to 8 KiB.

The repository executes the existing procedure `is_security.fsp_sms_user_profile_gk` with exactly:

| Parameter | Oracle type | Direction | Value |
| --- | --- | --- | --- |
| puser_id | NVARCHAR2, size 200 | IN | Entered User Id |
| presult_set_cur | SYS_REFCURSOR | OUT | Result cursor |

The entered password is not passed to Oracle. No database objects, migrations, direct table queries or runtime parameter discovery are introduced. The existing `ConnectionStrings:Oracle` configuration and stored-procedure executor are used, with cancellation and command timeout propagation.

The mapper reads USER_ID, USER_NM, HOME_BRANCH_ID, BANK_STAFF_FLAG, AUTHENTICATION_TYPE_ID, PASSWORD_STRING, USER_STATUS_ACTIVE_FLAG, USER_PROFILE_CLOSED_FLAG and FORCE_PASSWORD_CHANGED_FLAG. PASSWORD_STRING and BANK_STAFF_FLAG remain server-side and are excluded from JSON serialization. Security-question answers, account/contact details, unrelated role flags and the remaining cursor columns are not returned or stored in the session. Zero rows represents an unknown user; multiple rows fail with a sanitized data-access error.

## Password verification

The API requires verified passwords in every environment. It checks the returned user profile and calls `LegacyPasswordVerifier` for an active, open, matching user whose `HOME_BRANCH_ID` exactly matches the configured `Login:branch_id` string and whose `BANK_STAFF_FLAG` matches `Login:bank_staff_flag`. A successful profile lookup alone cannot create a session, and existing profile-preview cookies no longer authorize protected endpoints.

Set the authorized branch in .NET User Secrets for local Development with `dotnet user-secrets set "Login:branch_id" "0001" --project src/ICare.Api`. Set the staff flag with `dotnet user-secrets set "Login:bank_staff_flag" "0" --project src/ICare.Api`. The branch identifier is a string so leading zeros are significant. The staff flag is matched against the numeric cursor value (0 or 1). Missing or mismatched branch and staff flag values are rejected before contacting the password decryption service, using the generic invalid-credentials response. Missing or invalid authorization configuration prevents login. Configure the same keys through the approved production configuration or secret store and restart the API after a change.

The verifier calls the configured legacy service using the contracts confirmed in its OpenAPI document:

| Endpoint | JSON request | JSON response |
| --- | --- | --- |
| POST `/api/auth/login` | `userId`, `password` (service credentials) | `accessToken`, `tokenType`, `expiresAtUtc` |
| POST `/api/transform/decrypt` | `encryptedText` (Oracle `PASSWORD_STRING`) | `plainText` |

The JWT is sent in the Authorization bearer header on the decrypt request. The verifier compares the decrypted value with the entered password exactly, including case and whitespace. An invalid password or unusable encrypted value produces the generic invalid-credentials response. A rejected service login, invalid token, or service failure produces HTTP 503 with a generic message. A decrypt response of HTTP 401 triggers one fresh service authentication and retry. No token, password or ciphertext is logged or returned to Angular. Password-change-required profiles remain blocked until that flow is implemented.

Configure `PasswordDecryption:BaseUrl`, `PasswordDecryption:ServiceUserId`, `PasswordDecryption:ServicePassword` and optionally `PasswordDecryption:TimeoutSeconds` (1–120, default 30). Store credentials in .NET User Secrets for local Development and an approved secret store in production. The supplied internal HTTP endpoint is configured in `appsettings.Development.json` with `PasswordDecryption:AllowInsecureHttp=true`; production requires HTTPS by default. Use HTTPS or an organization-approved protected transport because credentials, bearer tokens and decrypted values are sensitive.

## Session flow

After a verified login, the API returns `userId`, `userName`, `homeBranchId`, `accessToken`, `tokenType` and `expiresAtUtc`. The ICare access token is signed and encrypted. It carries `user_id`, `customer_id`, `user_nm`, `user_address`, `acc_no`, `home_branch_id`, `home_branch_nm` and `bank_staff_flag` inside the encrypted payload. Oracle provides the profile fields and the branch directory supplies the branch name when available. Account and customer identifiers retain leading zeroes.

Configure different, random 32-byte Base64 values for `Jwt:SigningKey` and `Jwt:EncryptionKey` in Development User Secrets or the deployment secret store before starting the API. Optional settings are `Jwt:Issuer` (default `ICare.Api`), `Jwt:Audience` (default `ICare.Web`) and `Jwt:LifetimeMinutes` (default 20).

Angular keeps the access token in memory and adds `Authorization: Bearer <token>` to protected same-origin API requests. The API checks the token signature, issuer, audience, expiry, session and branch/staff authorization. The HttpOnly `ICare.Session` cookie restores the token through GET `/api/auth/session` after a reload, within the original expiry. POST `/api/auth/logout` revokes the session and clears the cookie. Sessions currently live in the API process, so restarting it requires users to sign in again. Deployments with multiple API instances need a shared session store, shared keys, and shared ASP.NET Data Protection configuration.

Angular no longer accepts demo/demo123 or a browser-storage session marker. It posts the two input fields to the API and navigates to Home only after HTTP 200. Refresh checks the server session. Password is cleared from the form after submission and is not persisted. HTTP 401 shows a generic invalid-credentials message; HTTP 503 shows a configuration/dependency message without server error details. Login and session checks have request timeouts. Logout failures leave the current view open with a retry message rather than claiming the server session was removed.

## Validation

Backend unit tests cover Oracle command bindings and cursor mapping, request validation, session safety, invalid accounts, and the mocked legacy HTTP token/decrypt contracts, including exact password comparison, rejected decryption, token renewal, and unavailable-service handling. Angular tests verify POST payloads, error states, navigation only after server success, session restoration and server logout. Live Oracle login queries require an authorized test account.

An isolated API smoke test returned 200 for health, 401 for anonymous session/branch/log requests, and 400 for invalid login payloads or missing application headers, without invoking Oracle. The temporary API was stopped after verification. This sandbox identity could not access the existing Windows-protected ASP.NET Data Protection key ring; real session-cookie issuance must be verified under the intended target service identity and its key-store permissions. Existing keys were not changed or decrypted by application code.
