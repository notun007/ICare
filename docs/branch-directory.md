# Branch dropdown and ASMX integration

The Authorization logs screen loads its Branch ID dropdown from GET /api/branches. The selected option submits BRANCH_ID, not its display label, in the existing branchId query parameter. Values retain leading zeroes.

## Backend request

The normal API configuration sends a SOAP 1.1 POST from the API server to:

http://dcvtibank/wsBankUltimusSpark.Service/wsEnquiry.asmx

Content-Type is `text/xml; charset=utf-8` and SOAPAction is `"http://wsBankUltimus.service.org//EnquiryGetBranchInfo"`. The envelope Header contains `WsEnquiryAuthHeader` with `UserName` and `Password`. The Body contains `EnquiryGetBranchInfo` with `pName_Value_List` fixed to `5`. Operation and authentication elements use namespace `http://wsBankUltimus.service.org//`. XML construction escapes credentials correctly; no request body or credentials are logged.

The URL is configured only on the API, not in Angular:

```json
"BranchDirectory": {
  "BaseUrl": "http://dcvtibank/wsBankUltimusSpark.Service/wsEnquiry.asmx",
  "TimeoutSeconds": 15,
  "UseSampleData": false,
  "UserName": "",
  "Password": ""
}
```

Environment overrides use BranchDirectory__BaseUrl and BranchDirectory__TimeoutSeconds. BaseUrl must be the ASMX endpoint itself, without an operation suffix or query string. The API server must resolve dcvtibank and reach the intranet service; public internet is not required.

Set `UserName` and `Password` in the `BranchDirectory` section of `src/ICare.Api/appsettings.json` on the API server, replacing the empty values with the service credentials. The existing options binding reads both values and supplies them to the SOAP authentication header. Restart the API after editing. The distributed source keeps these fields empty; actual credentials must be filled in on the destination machine.

ASP.NET configuration precedence still applies: appsettings.Development.json (or the active environment's settings file), Development User Secrets, environment variables `BranchDirectory__UserName` / `BranchDirectory__Password`, and command-line settings can override appsettings.json. Update or remove conflicting overrides if the file values are not being used. Missing credentials return HTTP 503 before contacting the service and leave a configuration warning in API logs. Sample mode does not require credentials. The supplied HTTP endpoint transmits the SOAP credentials without transport encryption; configure an HTTPS endpoint if the service supports it.

The adapter reads `Envelope / Body / EnquiryGetBranchInfoResponse / EnquiryGetBranchInfoResult / AccountDetail`, using the SOAP 1.1 envelope namespace and the service namespace above. The parser also retains support for standalone ArrayOfAccountDetail XML. It returns only BRANCH_ID and the first non-blank name from BRANCH_NM, then BR_NM; if both names are blank it uses the ID as the label. It trims values, skips blank IDs, removes duplicate IDs, and sorts by ID. Other account/balance/date fields are never returned to Angular. SOAP faults, missing/nil result elements, unexpected/invalid XML, oversized responses, HTTP failures and timeouts become a sanitized HTTP 503, not a fake successful list. SOAP fault text is not exposed or logged. An empty result element is a valid empty branch list. Redirects are not followed.

XML DTDs/external entities are prohibited. The HTTP body/XML document is limited to 1 MiB/1,048,576 characters and at most 5000 distinct branches. Timeout is configurable from 1 to 120 seconds. Request cancellation is propagated. No branch data or response body is logged. Normal TLS validation applies if the service is configured with HTTPS.

## UI behavior

- Automatically fetch branches when opening /authorization-logs.
- Display ID — name, retaining default 0001 only when the service actually returns it.
- Require selection if 0001 is absent; never insert a fictitious live option.
- Disable record loading while branches are loading, unavailable, empty or no valid branch is selected.
- Show loading, no-branches, and service-error/retry states.
- Reset selects 0001 only if it exists in the currently loaded list.

## Offline preview and deployment

The sample launch profile explicitly enables BranchDirectory__UseSampleData=true along with the existing fictional authorization logs. It returns 0001 / Sample branch and 0002 / Second sample branch, and the screen labels the branch list as sample data. Sample branches are prohibited outside Development and never used as a fallback for a real service failure.

On the destination machine configure the SOAP credentials, use the normal http/https/IIS Express profile, set BranchDirectory:UseSampleData=false, and verify GET /api/branches returns isSampleData=false. Keep the Angular /api proxy pointing to the API's actual listening address (http://localhost:5100 for the http profile). No browser-to-ASMX request or extra CORS configuration is required. Reuse the target's already installed Angular dependencies; this feature adds no npm or NuGet dependencies.

The internal ASMX service was not contacted on this development machine. XML parsing and HTTP behavior are verified with fake HTTP handlers and the supplied XML contract; actual intranet connectivity, authentication and returned branch names must be checked on the destination machine.

## Verification

All 51 backend tests passed with zero build warnings/errors. SOAP tests verify the POST endpoint, SOAPAction, content type, authentication header with XML special characters, parameter 5, namespaced response mapping, empty lists, SOAP faults, missing/nil results, absent credentials, response size, timeout and cancellation. Earlier frontend verification covered sample branch labels/default selection and loading/error states. Actual intranet service connectivity and real credentials remain untested here.
