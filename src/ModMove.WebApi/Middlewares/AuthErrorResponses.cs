using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;

namespace ModMove.WebApi.Middlewares;

/// <summary>
/// A 401/403 from the JWT layer never reaches <see cref="ExceptionHandlingMiddleware"/>; without these events it has an
/// empty body. Gives it the same ProblemDetails { status, title, detail, code, traceId } as every other error (DEF-006).
/// </summary>
public static class AuthErrorResponses
{
    public static readonly JwtBearerEvents Events = new()
    {
        OnChallenge = async context =>
        {
            context.HandleResponse(); // replaces the default empty 401
            context.Response.Headers.WWWAuthenticate = JwtBearerDefaults.AuthenticationScheme;
            await WriteAsync(context.HttpContext, StatusCodes.Status401Unauthorized, "Unauthorized",
                "Sign in again: the access token is missing, invalid or expired.", "UNAUTHORIZED");
        },
        OnForbidden = context => WriteAsync(context.HttpContext, StatusCodes.Status403Forbidden, "Forbidden",
            "This account cannot use this endpoint.", "FORBIDDEN"),
    };

    private static Task WriteAsync(HttpContext http, int status, string title, string detail, string code)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail, Instance = http.Request.Path };
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = http.TraceIdentifier;
        http.Response.StatusCode = status;
        return http.Response.WriteAsJsonAsync(problem, (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json", http.RequestAborted);
    }
}
