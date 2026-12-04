// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Modified by Rock Solid Knowledge Ltd. Copyright in modifications 2026, Rock Solid Knowledge Ltd.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.


using Open.IdentityServer.Models;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using Open.IdentityServer.Configuration;
using Open.IdentityServer.Utility;

namespace Open.IdentityServer.Extensions;

/// <summary>
/// Extensions for Token
/// </summary>
public static class TokenExtensions
{
    /// <summary>
    /// Creates the default JWT payload.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">The options</param>
    /// <param name="logger">The logger.</param>
    /// <returns>A <see cref="JwtPayload"/> populated with the issuer, audiences, expiration, and all claims from <paramref name="token"/>, with JSON-valued claims, scope, and AMR claims handled appropriately.</returns>
    /// <exception cref="Exception">Thrown when a JSON-valued claim cannot be parsed, two conflicting JSON claims exist for the same key, or an unsupported JSON value type is encountered.</exception>
    public static JwtPayload CreateJwtPayload(this Token token, TimeProvider clock, IdentityServerOptions options, ILogger logger)
    {
        var now = clock.GetUtcNow();
        DateTime? issuedAt = token.Claims.Any(x => x.Type == JwtClaimTypes.IssuedAt) ? null : now.UtcDateTime;
        var payload = new JwtPayload(
            token.Issuer,
            null,
            null,
            now.UtcDateTime,
            now.UtcDateTime.AddSeconds(token.Lifetime),
            issuedAt);

        foreach (var aud in token.Audiences)
        {
            payload.AddClaim(new Claim(JwtClaimTypes.Audience, aud));
        }

        var nonStandardClaims = token.Claims.Where(x => x.Type != JwtClaimTypes.Issuer &&
                                                        x.Type != JwtClaimTypes.Audience &&
                                                        x.Type != JwtClaimTypes.NotBefore &&
                                                        x.Type != JwtClaimTypes.Expiration).ToArray();

        var amrClaims = nonStandardClaims.Where(x => x.Type == JwtClaimTypes.AuthenticationMethod).ToArray();
        var scopeClaims = nonStandardClaims.Where(x => x.Type == JwtClaimTypes.Scope).ToArray();
        var jsonClaims = nonStandardClaims.Where(x => x.ValueType == IdentityServerConstants.ClaimValueTypes.Json).ToList();
            
        // add confirmation claim if present (it's JSON valued)
        if (token.Confirmation.IsPresent())
        {
            jsonClaims.Add(new Claim(JwtClaimTypes.Confirmation, token.Confirmation, IdentityServerConstants.ClaimValueTypes.Json));
        }

        var normalClaims = nonStandardClaims
            .Except(amrClaims)
            .Except(jsonClaims)
            .Except(scopeClaims);

        payload.AddClaims(normalClaims);

        // scope claims
        if (!scopeClaims.IsNullOrEmpty())
        {
            var scopeValues = scopeClaims.Select(x => x.Value).ToArray();

            if (options.EmitScopesAsSpaceDelimitedStringInJwt)
            {
                payload.Add(JwtClaimTypes.Scope, string.Join(" ", scopeValues));
            }
            else
            {
                payload.Add(JwtClaimTypes.Scope, scopeValues);
            }
        }

        // amr claims
        if (!amrClaims.IsNullOrEmpty())
        {
            var amrValues = amrClaims.Select(x => x.Value).Distinct().ToArray();
            payload.Add(JwtClaimTypes.AuthenticationMethod, amrValues);
        }
            
        // deal with json types
        // calling ToArray() to trigger JSON parsing once and so later 
        // collection identity comparisons work for the anonymous type
        try
        {
            var jsonTokens = jsonClaims.Select(x => new { x.Type, JsonValue = JsonDocument.Parse(x.Value).RootElement }).ToArray();

            var jsonObjects = jsonTokens.Where(x => x.JsonValue.ValueKind == JsonValueKind.Object).ToArray();
            var jsonObjectGroups = jsonObjects.GroupBy(x => x.Type).ToArray();
            foreach (var group in jsonObjectGroups)
            {
                if (payload.ContainsKey(group.Key))
                {
                    throw new Exception($"Can't add two claims where one is a JSON object and the other is not a JSON object ({group.Key})");
                }

                if (group.Skip(1).Any())
                {
                    // add as array
                    payload.Add(group.Key, group.Select(x => x.JsonValue).ToArray());
                }
                else
                {
                    // add just one
                    payload.Add(group.Key, group.First().JsonValue);
                }
            }

            var jsonArrays = jsonTokens.Where(x => x.JsonValue.ValueKind == JsonValueKind.Array).ToArray();
            var jsonArrayGroups = jsonArrays.GroupBy(x => x.Type).ToArray();
            foreach (var group in jsonArrayGroups)
            {
                if (payload.ContainsKey(group.Key))
                {
                    throw new Exception(
                        $"Can't add two claims where one is a JSON array and the other is not a JSON array ({group.Key})");
                }

                var newArr = new List<JsonElement>();
                foreach (var arrays in group)
                {
                    var arr = arrays.JsonValue.EnumerateArray();
                    newArr.AddRange(arr);
                }

                // add just one array for the group/key/claim type
                payload.Add(group.Key, newArr.ToArray());
            }

            var unsupportedJsonTokens = jsonTokens.Except(jsonObjects).Except(jsonArrays).ToArray();
            var unsupportedJsonClaimTypes = unsupportedJsonTokens.Select(x => x.Type).Distinct().ToArray();
            if (unsupportedJsonClaimTypes.Any())
            {
                throw new Exception(
                    $"Unsupported JSON type for claim types: {unsupportedJsonClaimTypes.Aggregate((x, y) => x + ", " + y)}");
            }

            return payload;
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "Error creating a JSON valued claim");
            throw;
        }
    }

    /// <summary>
    /// Refreshed JTI claim if exists on <see cref="Token"/>
    /// </summary>
    /// <param name="token">token to update claims collection on</param>
    public static void RefreshJti(this Token token)
    {
        var existingJti = token.Claims.Where(x => x.Type == JwtClaimTypes.JwtId).ToList();
        if (existingJti.Count == 0)
        {
            return;
        }
        
        //Should only be one claim matching but remove all if there are multiple
        foreach (var jti in existingJti)
        {
            token.Claims.Remove(jti);
        }
        token.Claims.Add(new Claim(JwtClaimTypes.JwtId, CryptoRandom.CreateUniqueId(16, CryptoRandom.OutputFormat.Hex)));
    }

    /// <summary>
    /// Takes the confirmation value and updates the claims array with its current value
    /// </summary>
    /// <param name="token">token to update</param>
    public static void UpdateConfirmationClaim(this Token token)
    {
        if (!string.IsNullOrWhiteSpace(token.Confirmation))
        {
            var existingClaims = token.Claims.Where(x => x.Type == JwtClaimTypes.Confirmation).ToList();
            foreach (var existingClaim in existingClaims)
            {
                token.Claims.Remove(existingClaim);
            }
            
            token.Claims.Add(new Claim(JwtClaimTypes.Confirmation, token.Confirmation, JsonClaimValueTypes.Json));
        }
    }
}