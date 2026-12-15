// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Open.IdentityServer.Test.Utilities;

public class DPoPProofGenerator
{
    public static SecurityKey CreateDPoPKey(string algorithm = SecurityAlgorithms.EcdsaSha256) =>
        GenerateSecurityKey(algorithm);

    public static string Thumprint(SecurityKey key)
    {
        JsonWebKey jwk = JsonWebKeyConverter.ConvertFromSecurityKey(key);
        
        if (!jwk.CanComputeJwkThumbprint())
            throw new ArgumentException("The JWK does not contain the required public key fields.", nameof(jwk));

        return Base64UrlEncoder.Encode(jwk.ComputeJwkThumbprint());
    }

    /// <summary>
    /// Creates a DPoP proof JWT. Parameters allow producing invalid proofs for negative tests.
    /// </summary>
    public string CreateDPoPProof(
        string url,
        string method = "POST",
        SecurityKey? signingKey = null,
        SecurityKey? headerKey = null,
        string signingAlg = SecurityAlgorithms.EcdsaSha256,
        DateTimeOffset? iat = null,
        string? jti = null,
        string? nonce = null,
        string? accessToken = null,
        string? typ = "dpop+jwt",
        bool includeJwk = true,
        bool includeWholeKey = false,
        Dictionary<string, object>? partialPrivate = null)
    {
        signingKey ??= CreateDPoPKey(signingAlg);

        JsonWebKey headerJwk = JsonWebKeyConverter.ConvertFromSecurityKey(headerKey ?? signingKey);

        // Only public parameters in the header
        
        var publicJwk = headerJwk.Kty switch
        {
            "EC" => new Dictionary<string, object?>
            {
                ["kty"] = headerJwk.Kty,
                ["crv"] = headerJwk.Crv,
                ["x"] = headerJwk.X,
                ["y"] = headerJwk.Y,
            },
            "RSA" => new Dictionary<string, object?>
            {
                ["kty"] = headerJwk.Kty,
                ["n"] = headerJwk.N,
                ["e"] = headerJwk.E,
            },
            "oct" => new Dictionary<string, object?>
            {
                ["kty"] = headerJwk.Kty,
                ["k"] = headerJwk.K,
            },
            _ => throw new NotSupportedException($"Unsupported JWK type: {headerJwk.Kty}")
        };

        foreach (var partial in partialPrivate ?? new Dictionary<string, object>())
        {
            publicJwk[partial.Key] = partial.Value;
        }

        var header = new Dictionary<string, object>
        {
            ["typ"] = typ ?? "dpop+jwt",
        };
        if (includeJwk)
        {
            header["jwk"] = includeWholeKey ? JsonSerializer.SerializeToElement(headerJwk) : publicJwk;
        }

        var payload = new Dictionary<string, object>
        {
            ["jti"] = jti ?? Guid.NewGuid().ToString("N"),
            ["htm"] = method,
            ["htu"] = url,
        };

        if (iat != null)
        {
            payload["iat"] = iat.Value.ToUnixTimeSeconds();
        }

        if (nonce != null)
        {
            payload["nonce"] = nonce;
        }

        if (accessToken != null)
        {
            // ath = base64url(SHA256(access token))
            payload["ath"] = Base64UrlEncoder.Encode(
                SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(accessToken)));
        }

        var handler = new JsonWebTokenHandler();
        return handler.CreateToken(
            JsonSerializer.Serialize(payload),
            new SigningCredentials(signingKey, signingAlg),
            header);
    }

    private static SecurityKey GenerateSecurityKey(string securityAlg)
    {
        return securityAlg switch
        {
            SecurityAlgorithms.RsaSha256 => new RsaSecurityKey(RSA.Create(2048)),
            SecurityAlgorithms.RsaSha384 => new RsaSecurityKey(RSA.Create(2048)),
            SecurityAlgorithms.RsaSha512 => new RsaSecurityKey(RSA.Create()),
            
            SecurityAlgorithms.RsaSsaPssSha256 => new RsaSecurityKey(RSA.Create(2048)),
            SecurityAlgorithms.RsaSsaPssSha384 => new RsaSecurityKey(RSA.Create(2048)),
            SecurityAlgorithms.RsaSsaPssSha512 => new RsaSecurityKey(RSA.Create(2048)),
            
            SecurityAlgorithms.EcdsaSha256 => new ECDsaSecurityKey(ECDsa.Create(ECCurve.NamedCurves.nistP256)),
            SecurityAlgorithms.EcdsaSha384 => new ECDsaSecurityKey(ECDsa.Create(ECCurve.NamedCurves.nistP384)),
            SecurityAlgorithms.EcdsaSha512 => new ECDsaSecurityKey(ECDsa.Create(ECCurve.NamedCurves.nistP521)),

            // Unsupported Key Algorithms
            SecurityAlgorithms.HmacSha256 => new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)),
            SecurityAlgorithms.HmacSha384 => new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(48)),
            SecurityAlgorithms.HmacSha512 => new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(64)),
            
            _ => throw new ArgumentOutOfRangeException(securityAlg)
        };
    }
}