namespace ICare.Application.AuthorizationLogFunctions;

public sealed record AuthorizationLogFunction(string FunctionId, string FunctionName);

public sealed record AuthorizationLogFunctionResult(
    IReadOnlyList<AuthorizationLogFunction> Items, bool IsSampleData = false);
