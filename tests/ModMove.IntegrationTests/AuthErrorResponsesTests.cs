using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using ModMove.WebApi.Middlewares;

namespace ModMove.IntegrationTests;

/// <summary>DEF-006: a 401/403 from the JWT layer has the same ProblemDetails body as every other error.</summary>
public class AuthErrorResponsesTests
{
    private static readonly AuthenticationScheme Scheme = new(JwtBearerDefaults.AuthenticationScheme, null, typeof(JwtBearerHandler));

    private static DefaultHttpContext NewContext()
    {
        var context = new DefaultHttpContext { TraceIdentifier = "trace-1" };
        context.Request.Path = "/api/customer/orders";
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static async Task<JsonElement> BodyOf(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return (await JsonDocument.ParseAsync(context.Response.Body)).RootElement;
    }

    [Fact]
    public async Task Missing_or_invalid_token_answers_401_problem_details_with_code_UNAUTHORIZED()
    {
        var context = NewContext();
        var challenge = new JwtBearerChallengeContext(context, Scheme, new JwtBearerOptions(), new AuthenticationProperties());

        await AuthErrorResponses.Events.OnChallenge(challenge);

        var body = await BodyOf(context);
        Assert.True(challenge.Handled);
        Assert.Equal(401, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType);
        Assert.Equal("Bearer", context.Response.Headers.WWWAuthenticate.ToString());
        Assert.Equal("UNAUTHORIZED", body.GetProperty("code").GetString());
        Assert.Equal(401, body.GetProperty("status").GetInt32());
        Assert.Equal("trace-1", body.GetProperty("traceId").GetString());
        Assert.Equal("/api/customer/orders", body.GetProperty("instance").GetString());
    }

    [Fact]
    public async Task Wrong_role_answers_403_problem_details_with_code_FORBIDDEN()
    {
        var context = NewContext();
        context.Response.StatusCode = StatusCodes.Status403Forbidden; // JwtBearerHandler sets it before the event

        await AuthErrorResponses.Events.OnForbidden(new ForbiddenContext(context, Scheme, new JwtBearerOptions()));

        var body = await BodyOf(context);
        Assert.Equal(403, context.Response.StatusCode);
        Assert.Equal("FORBIDDEN", body.GetProperty("code").GetString());
        Assert.Equal("trace-1", body.GetProperty("traceId").GetString());
    }
}
