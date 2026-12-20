# Authorization log feature

## Endpoint and procedure

GET /api/authorization-logs

Select a Function to load the grid. Changing the Function or Home Branch reloads it. Opening the page loads the dropdowns without querying the grid.

| Filter | Source | Oracle parameter | Type |
| --- | --- | --- | --- |
| Home branch | `home_branch_id` from the validated ICare JWT | pbranch_id | NVARCHAR2 IN |
| userId | `user_id` from the validated ICare JWT | puser_id | NVARCHAR2 IN |
| functionId | Required query parameter | pfunction | NVARCHAR2 IN |
| logStatus | Fixed to `U` | plog_status | NVARCHAR2 IN |
| verificationFlag | Fixed to `1` | pVERIFICATION_FLAG | NVARCHAR2 IN |

The Oracle procedure requires the authenticated user's home branch to open its result cursor. With verification flag `1`, it can return authorized rows from other branches. The optional `branchId` query parameter filters those rows in the API. Omitting it returns all rows from the procedure.

The fixed procedure name is `is_admin.get_is_sms_nft_authorz_log_ibu`. Its output is `psms_nft_authorz_log_cursor OUT SYS_REFCURSOR`. No procedure name or SQL is accepted from the client. No database migration/scaffolding is used.

Example request:

```http
GET /api/authorization-logs?functionId=0633011&branchId=0001
Authorization: Bearer <access_token>
```

Response: `{ "items": [...], "totalCount": 3, "isSampleData": false }`. HTTP 200 with an empty items array means no matching records; 400 means invalid inputs; 503 is a sanitized data-access failure. The response is marked no-store. Error responses/logs do not expose Oracle error text, connection strings, parameter values or returned data.

## Function dropdown

`GET /api/authorization-log-functions` supplies the Function dropdown and calls the fixed procedure `is_admin.get_is_nft_auth_log_func_ibu` with `PBRANCH_ID`, `PUSER_ID`, `PVERIFICATION_FLAG`, and `PAUTHORZ_LOG_FUNC_CURSOR OUT SYS_REFCURSOR`. Temporarily, the three input values are hard-coded in Infrastructure as `0001`, `nazifa.islam`, and `1` respectively.

The cursor's `FUNCTION_ID` is returned as `functionId` and used as the option value. `FUNCTION_NM` is returned as `functionName` and is the visible option text. `FAST_PATH_NO` is not used by this screen. The client refreshes the list when Home Branch, User ID, or Verification Flag changes and continues sending the selected `functionId` to the authorization-log endpoint.

## Cursor mapping assumptions

All 23 supplied columns are mapped: branch_id, queue_id, function_id, table_name, table_rowid, column_name, data_type, old_value, new_value, action_status, remarks, make_by, make_dt, auth_1st_by, auth_2nd_by, auth_1st_dt, auth_2nd_dt, primary_table_flag, log_status, target_path, function_nm, menu_id and app_method_id. JSON uses corresponding camelCase properties (for example auth1stBy, makeDt, appMethodId).

Identifiers/flags/text are nullable strings to preserve leading zeroes and avoid JavaScript integer precision loss. Oracle NUMBER and text/CLOB values are converted inside Infrastructure. The three date fields are assumed to be Oracle DATE/TIMESTAMP values. They are nullable DateTime values serialized without an invented UTC offset and displayed as database wall time. The original SELECT did not include SQL data types, so verify these three types and all column aliases on the database-connected server; update the mapper if the actual cursor returns formatted date strings or time-zone timestamps.

The existing Oracle:MaxRows limit (1000 by default) applies to the fetched cursor. The endpoint does not silently truncate; exceeding the limit is a data-access error. Grid search, sorting and pages operate on all rows returned in this single request. They are not database pagination. Add paging parameters to the stored procedure before supporting larger result sets; raising MaxRows alone does not implement database paging.

## Local preview without Oracle

The normal http/https profiles use Oracle, and appsettings.json sets AuthorizationLogs:UseSampleData to false. To preview this feature on a machine without database connectivity:

```powershell
Set-Location D:\SEBL\Projects\GitHub\ICare
dotnet run --project src/ICare.Api --launch-profile sample
```

Start the separate Angular application with npm start, then open http://localhost:4200/authorization-logs and choose Load records. The sample profile explicitly enables Development-only fictional data. Both JSON and the screen label it as sample data. There is no automatic fallback from a failed database request to sample records. The supplied defaults return three fictional rows; changing any filter yields an empty sample result. Sample mode is rejected outside Development.

## Move to the database-connected server

1. Copy both source workspaces. Development user secrets do not travel with them; configure ConnectionStrings:Oracle privately on the API server (Manage User Secrets for Development, an approved server secret/environment configuration for deployment).
2. Use .NET 10 and a supported Node version. Restore/build the API and run the http or https launch profile, not sample. Ensure AuthorizationLogs:UseSampleData and any AuthorizationLogs__UseSampleData environment override are false.
3. Have the DBA verify connectivity, the package owner/synonym, execute permission and the exact cursor signature/types. Adjust the fixed procedure name in Infrastructure only if schema qualification is required. No DDL, migrations or test database queries are run during startup.
4. Run npm ci and npm start in ICare.Web. The local development proxy forwards /api to http://localhost:5100. The browser calls only /api; production hosting must route that prefix to ICare.Api and provide Angular SPA fallback. For deployed output use dotnet publish src/ICare.Api -c Release and npm run build in the separate Angular workspace.
5. Verify the signed-in user’s Oracle role and function grants for both a selected branch and an omitted branch. The procedure applies those grants using the authenticated user ID.
6. Open /authorization-logs, load records, verify isSampleData is false, and compare counts/values with the DBA-approved procedure output. Verify nulls, long values and date/time semantics.

No Oracle connection or stored procedure execution was performed on this development machine for this feature. Tests use closed commands, DataTable readers, fake repositories and the explicitly selected sample adapter.

## Feature verification

- All 29 backend tests passed, including the exact procedure signature, every cursor column, Unicode/null values, large identifiers, request validation, cancellation and explicit sample-mode selection.
- All 10 Angular tests passed, including default/edited filters, safe text rendering, all grid columns, search, sorting, pagination, full details, empty/error states and cancellation.
- Offline HTTP checks verified default sample rows, all 23 fields, no-store headers, empty filtered results, validation status 400, generated OpenAPI and the Angular proxy.
- In-app browser QA verified /authorization-logs title/content, load -> three labeled sample records, search -> one row, record details -> 23 fields, unmatched branch -> empty state, and descending queue sort. No relevant console warnings/errors or framework overlay appeared.
- Desktop and 390x844 viewport layouts were inspected. Narrow-screen filter overflow was fixed and the page was rechecked without document horizontal overflow; the wide table scrolls inside its own region.

Actual Oracle connectivity, execute grants, database cursor types and procedure results remain to be verified on the destination server. Client-side paging was tested with 30 mocked records. No live database calls were made.
