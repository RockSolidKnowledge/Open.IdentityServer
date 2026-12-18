using System;
using System.Linq;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace Open.IdentityServer.Extensions;

/// <summary>
/// <see cref="JsonWebKey"/> extension methods
/// </summary>
public static class JsonWebKeyExtensions
{
    /// <summary>
    /// Checks if <see cref="JsonElement"/> that represents JWK contains any private key material. Only supports 'RSA', 'EC', and 'AKP' key
    /// types
    /// </summary>
    /// <param name="jwkJson"><see cref="JsonElement"/> object initialised using JWK json</param>
    /// <returns><see langword="true"/> if any private key material is detected, <see langword="false"/> if none</returns>
    public static bool JsonWebKeyJsonContainsPrivateKeyMaterial(this JsonElement jwkJson)
    {
        var keyType = jwkJson.GetProperty(JsonWebKeyParameterNames.Kty).GetString();

        if (keyType != JsonWebAlgorithmsKeyTypes.RSA &&
            keyType != JsonWebAlgorithmsKeyTypes.EllipticCurve &&
            keyType != JsonWebAlgorithmsKeyTypes.Akp)
        {
            throw new UnsupportedJwkTypeException(keyType);
        }
        
        string[] privateParameters = [
            JsonWebKeyParameterNames.D, JsonWebKeyParameterNames.DP, JsonWebKeyParameterNames.DQ,
            JsonWebKeyParameterNames.P, JsonWebKeyParameterNames.Q, JsonWebKeyParameterNames.QI,
            JsonWebKeyParameterNames.Oth, JsonWebKeyParameterNames.Priv, JsonWebKeyParameterNames.K,
        ];
        
        return privateParameters.Any(name => jwkJson.TryGetProperty(name, out _));
    }
}

/// <summary>
/// Exception thrown when an unsupported JSON web key type is encountered
/// </summary>
/// <param name="kty">Unsupported 'kty' value.</param>
public class UnsupportedJwkTypeException(string kty): Exception($"Unsupported JSON Web Key type '{kty}'");