using System;
using Microsoft.IdentityModel.Tokens;

namespace Open.IdentityServer.Extensions;

/// <summary>
/// <see cref="JsonWebKey"/> extension methods
/// </summary>
public static class JsonWebKeyExtensions
{
    /// <summary>
    /// Checks if <see cref="JsonWebKey"/> contains any private key material. Only supports 'RSA', 'EC', and 'AKP' key
    /// types
    /// </summary>
    /// <param name="jwk"></param>
    /// <returns><see langword="true"/> if any private key material is detected, <see langword="false"/> if none</returns>
    public static bool ContainsPrivateKeyMaterial(this JsonWebKey jwk)
    {
        return jwk.Kty switch
        {
            JsonWebAlgorithmsKeyTypes.RSA => jwk.D != null || jwk.DP != null || jwk.DQ != null || jwk.P != null ||
                                             jwk.Q != null || jwk.QI != null,
            JsonWebAlgorithmsKeyTypes.EllipticCurve => jwk.D != null,
            JsonWebAlgorithmsKeyTypes.Akp => !string.IsNullOrEmpty(jwk.Priv),
            _ => throw new UnsupportedJwkTypeException(jwk.Kty),
        };
    }
}

/// <summary>
/// Exception thrown when an unsupported JSON web key type is encountered
/// </summary>
/// <param name="kty">Unsupported 'kty' value.</param>
public class UnsupportedJwkTypeException(string kty): Exception($"Unsupported JSON Web Key type '{kty}'");