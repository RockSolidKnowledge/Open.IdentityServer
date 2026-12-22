using System;
using System.Linq;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Dpop;

namespace DPoPApi;

public sealed class DpopJwtBearerEvents : JwtBearerEvents
{
    private static readonly object AccessTokenKey = new();

    private readonly DpopProofValidator _validator;
    private readonly IJtiReplayCache _replayCache;
    private readonly ILogger<DpopJwtBearerEvents> _logger;

    public DpopJwtBearerEvents(
        DpopProofValidator validator,
        IJtiReplayCache replayCache,
        ILogger<DpopJwtBearerEvents> logger)
    {
        _validator = validator;
        _replayCache = replayCache;
        _logger = logger;
    }

    public override Task MessageReceived(MessageReceivedContext context)
    {
        var headers = context.Request.Headers.Authorization;

        if (headers.Count == 0)
        {
            context.NoResult();
            return Task.CompletedTask;
        }

        if (headers.Count != 1 ||
            !AuthenticationHeaderValue.TryParse(headers[0], out var authorization) ||
            !string.Equals(authorization.Scheme, "DPoP", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(authorization.Parameter))
        {
            context.Fail("A DPoP authorization header is required.");
            return Task.CompletedTask;
        }

        context.Token = authorization.Parameter;
        context.HttpContext.Items[AccessTokenKey] = authorization.Parameter;
        return Task.CompletedTask;
    }

    public override async Task TokenValidated(TokenValidatedContext context)
    {
        var proofs = context.Request.Headers["DPoP"];

        if (proofs.Count != 1 ||
            string.IsNullOrWhiteSpace(proofs[0]) ||
            context.HttpContext.Items[AccessTokenKey] is not string accessToken ||
            !TryGetJkt(context, out var jkt))
        {
            context.Fail("A DPoP proof and a bound access token are required.");
            return;
        }

        var result = await _validator.ValidateAsync(
            proofs[0],
            context.Request.Method,
            new Uri(context.Request.GetEncodedUrl()),
            accessToken,
            jkt,
            new DpopValidationOptions { JtiReplayCache = _replayCache },
            context.HttpContext.RequestAborted);

        if (!result.IsValid)
        {
            _logger.LogWarning(
                result.Error?.Exception,
                "DPoP proof validation failed: {FailureType}",
                result.Error?.FailureType);

            context.Fail("DPoP proof validation failed.");
        }
    }

    private static bool TryGetJkt(TokenValidatedContext context, out string jkt)
    {
        jkt = null;
        var claims = context.Principal?.FindAll("cnf").Take(2).ToArray();

        if (claims == null || claims.Length != 1)
            return false;

        try
        {
            using var document = JsonDocument.Parse(claims[0].Value);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return false;

            var properties = document.RootElement.EnumerateObject()
                .Where(p => p.NameEquals("jkt"))
                .Take(2)
                .ToArray();

            if (properties.Length != 1 ||
                properties[0].Value.ValueKind != JsonValueKind.String)
                return false;

            jkt = properties[0].Value.GetString();
            return !string.IsNullOrWhiteSpace(jkt);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}