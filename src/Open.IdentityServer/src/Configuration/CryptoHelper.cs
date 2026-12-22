// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Modified by Rock Solid Knowledge Ltd. Copyright in modifications 2026, Rock Solid Knowledge Ltd.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using Microsoft.IdentityModel.Tokens;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Open.IdentityServer.Utility;
using Open.IdentityServer.Utility.X509;

namespace Open.IdentityServer.Configuration;

/// <summary>
/// Crypto helper
/// </summary>
public static class CryptoHelper
{
    /// <summary>
    /// Creates a new RSA security key.
    /// </summary>
    /// <returns>A new <see cref="RsaSecurityKey"/> with a randomly generated key ID.</returns>
    public static RsaSecurityKey CreateRsaSecurityKey(int keySize = 2048)
    {
        return new RsaSecurityKey(RSA.Create(keySize))
        {
            KeyId = CryptoRandom.CreateUniqueId(16, CryptoRandom.OutputFormat.Hex)
        };
    }

    /// <summary>
    /// Creates a new ECDSA security key.
    /// </summary>
    /// <param name="curve">The name of the curve as defined in
    /// https://tools.ietf.org/html/rfc7518#section-6.2.1.1.</param>
    /// <returns>A new <see cref="ECDsaSecurityKey"/> for the specified curve with a randomly generated key ID.</returns>
    public static ECDsaSecurityKey CreateECDsaSecurityKey(string curve = JsonWebKeyECTypes.P256)
    {
        return new ECDsaSecurityKey(ECDsa.Create(GetCurveFromCrvValue(curve)))
        {
            KeyId = CryptoRandom.CreateUniqueId(16, CryptoRandom.OutputFormat.Hex)
        };
    }

    /// <summary>
    /// Creates an RSA security key.
    /// </summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="id">The identifier.</param>
    /// <returns>A <see cref="RsaSecurityKey"/> initialised from <paramref name="parameters"/> with <see cref="Microsoft.IdentityModel.Tokens.SecurityKey.KeyId"/> set to <paramref name="id"/>.</returns>
    public static RsaSecurityKey CreateRsaSecurityKey(RSAParameters parameters, string id)
    {
        var key = new RsaSecurityKey(parameters)
        {
            KeyId = id
        };

        return key;
    }

    /// <summary>
    /// Creates the hash for the various hash claims (e.g. c_hash, at_hash or s_hash).
    /// </summary>
    /// <param name="value">The value to hash.</param>
    /// <param name="tokenSigningAlgorithm">The token signing algorithm</param>
    /// <returns>The Base64Url-encoded left-half hash of <paramref name="value"/> using the hash algorithm that corresponds to <paramref name="tokenSigningAlgorithm"/>.</returns>
    public static string CreateHashClaimValue(string value, string tokenSigningAlgorithm)
    {
        // The OpenID Connect Token Hash Algorithm Implementer's Guide (draft 00) maps ML-DSA to SHAKE256 with 64 bytes
        // of output; the claim is its left-most half, as for every other algorithm.
        if (tokenSigningAlgorithm.IsMlDsaAlgorithm())
        {
            var digest = Shake256.HashData(Encoding.ASCII.GetBytes(value), 64);
            return Base64Url.Encode(digest[..32]);
        }

        using var sha = GetHashAlgorithmForSigningAlgorithm(tokenSigningAlgorithm);
        var hash = sha.ComputeHash(Encoding.ASCII.GetBytes(value));
        var size = (sha.HashSize / 8) / 2;

        var leftPart = new byte[size];
        Array.Copy(hash, leftPart, size);

        return Base64Url.Encode(leftPart);
    }

    /// <summary>
    /// Returns the matching hashing algorithm for a token signing algorithm
    /// </summary>
    /// <param name="signingAlgorithm">The signing algorithm</param>
    /// <returns>A <see cref="HashAlgorithm"/> instance (SHA-256, SHA-384, or SHA-512) matching the bit size suffix of <paramref name="signingAlgorithm"/>.</returns>
    public static HashAlgorithm GetHashAlgorithmForSigningAlgorithm(string signingAlgorithm)
    {
        var signingAlgorithmBits = int.Parse(signingAlgorithm.Substring(signingAlgorithm.Length - 3));

        return signingAlgorithmBits switch
        {
            256 => SHA256.Create(),
            384 => SHA384.Create(),
            512 => SHA512.Create(),
            _ => throw new InvalidOperationException($"Invalid signing algorithm: {signingAlgorithm}"),
        };
    }

    /// <summary>
    /// Returns <see langword="true"/> if the algorithm is an RSA algorithm (RSxxx or PSxxx)
    /// </summary>
    /// <param name="algorithm">The algorithm to check.</param>
    /// <returns><see langword="true"/> if the algorithm is an RSA algorithm; otherwise, <see langword="false"/>.</returns>
    public static bool IsRsaAlgorithm(this string algorithm)
    {
        return algorithm.StartsWith('R') || algorithm.StartsWith('P');
    }

    /// <summary>
    /// Returns <see langword="true"/> if the algorithm is an EC algorithm (Exxx)
    /// </summary>
    /// <param name="algorithm">The algorithm to check.</param>
    /// <returns><see langword="true"/> if the algorithm is an EC algorithm; otherwise, <see langword="false"/>.</returns>
    public static bool IsEcAlgorithm(this string algorithm)
    {
        return algorithm.StartsWith('E');
    }

    /// <summary>
    /// Returns the matching named curve for a given algorithm
    /// </summary>
    /// <param name="algorithm">The algorithm to get the curve name for.</param>
    /// <returns>The name of the curve corresponding to the algorithm.</returns>
    /// <exception cref="NotSupportedException">The supplied <paramref name="algorithm"/> is not supported.</exception>
    public static string GetCurveNameForAlgorithm(this string algorithm)
    {
        return algorithm switch
        {
            "ES256" => "P-256",
            "ES384" => "P-384",
            "ES512" => "P-521",
            _ => throw new NotSupportedException($"Unexpected algorithm value for EC Curve: {algorithm}")
        };
    }

    /// <summary>
    /// Returns the matching named curve for RFC 7518 crv value
    /// </summary>
    internal static ECCurve GetCurveFromCrvValue(string crv)
    {
        return crv switch
        {
            JsonWebKeyECTypes.P256 => ECCurve.NamedCurves.nistP256,
            JsonWebKeyECTypes.P384 => ECCurve.NamedCurves.nistP384,
            JsonWebKeyECTypes.P521 => ECCurve.NamedCurves.nistP521,
            _ => throw new InvalidOperationException($"Unsupported curve type of {crv}"),
        };
    }

    /// <summary>
    /// Return the matching RFC 7518 crv value for curve
    /// </summary>
    internal static string GetCrvValueFromCurve(ECCurve curve)
    {
        return curve.Oid.Value switch
        {
            Constants.CurveOids.P256 => JsonWebKeyECTypes.P256,
            Constants.CurveOids.P384 => JsonWebKeyECTypes.P384,
            Constants.CurveOids.P521 => JsonWebKeyECTypes.P521,
            _ => throw new InvalidOperationException($"Unsupported curve type of {curve.Oid.Value} - {curve.Oid.FriendlyName}"),
        };
    }

    internal static bool IsValidCurveForAlgorithm(ECDsaSecurityKey key, string algorithm)
    {
        var parameters = key.ECDsa.ExportParameters(false);

        if (algorithm == SecurityAlgorithms.EcdsaSha256 && parameters.Curve.Oid.Value != Constants.CurveOids.P256
            || algorithm == SecurityAlgorithms.EcdsaSha384 && parameters.Curve.Oid.Value != Constants.CurveOids.P384
            || algorithm == SecurityAlgorithms.EcdsaSha512 && parameters.Curve.Oid.Value != Constants.CurveOids.P521)
        {
            return false;
        }

        return true;
    }
    internal static bool IsValidCrvValueForAlgorithm(string crv)
    {
        return crv == JsonWebKeyECTypes.P256 ||
               crv == JsonWebKeyECTypes.P384 ||
               crv == JsonWebKeyECTypes.P521;
    }

    /// <summary>
    /// Returns <see langword="true"/> if the algorithm is an ML-DSA algorithm (ML-DSA-44, ML-DSA-65 or ML-DSA-87)
    /// </summary>
    /// <param name="algorithm">The algorithm to check.</param>
    /// <returns><see langword="true"/> if the algorithm is an ML-DSA algorithm; otherwise, <see langword="false"/>.</returns>
    internal static bool IsMlDsaAlgorithm(this string algorithm)
    {
        return algorithm is SecurityAlgorithms.MlDsa44 or SecurityAlgorithms.MlDsa65 or SecurityAlgorithms.MlDsa87;
    }

    // Valid when neither the key nor the algorithm is ML-DSA, or when both name the same parameter set.
    internal static bool IsValidMlDsaKeyForAlgorithm(SecurityKey key, string algorithm)
    {
        var keyAlgorithm = GetMlDsaAlgorithm(key);
        if (keyAlgorithm == null && key is not JsonWebKey { Kty: JsonWebAlgorithmsKeyTypes.Akp })
        {
            return !algorithm.IsMlDsaAlgorithm();
        }

        return keyAlgorithm == algorithm;
    }

    internal static string GetRsaSigningAlgorithmValue(IdentityServerConstants.RsaSigningAlgorithm value)
    {
        return value switch
        {
            IdentityServerConstants.RsaSigningAlgorithm.RS256 => SecurityAlgorithms.RsaSha256,
            IdentityServerConstants.RsaSigningAlgorithm.RS384 => SecurityAlgorithms.RsaSha384,
            IdentityServerConstants.RsaSigningAlgorithm.RS512 => SecurityAlgorithms.RsaSha512,

            IdentityServerConstants.RsaSigningAlgorithm.PS256 => SecurityAlgorithms.RsaSsaPssSha256,
            IdentityServerConstants.RsaSigningAlgorithm.PS384 => SecurityAlgorithms.RsaSsaPssSha384,
            IdentityServerConstants.RsaSigningAlgorithm.PS512 => SecurityAlgorithms.RsaSsaPssSha512,
            _ => throw new ArgumentException("Invalid RSA signing algorithm value", nameof(value)),
        };
    }

    internal static string GetECDsaSigningAlgorithmValue(IdentityServerConstants.ECDsaSigningAlgorithm value)
    {
        return value switch
        {
            IdentityServerConstants.ECDsaSigningAlgorithm.ES256 => SecurityAlgorithms.EcdsaSha256,
            IdentityServerConstants.ECDsaSigningAlgorithm.ES384 => SecurityAlgorithms.EcdsaSha384,
            IdentityServerConstants.ECDsaSigningAlgorithm.ES512 => SecurityAlgorithms.EcdsaSha512,
            _ => throw new ArgumentException("Invalid ECDsa signing algorithm value", nameof(value)),
        };
    }

    internal static X509Certificate2 FindCertificate(string name, StoreLocation location, NameType nameType)
    {
        X509Certificate2 certificate = null;

        if (location == StoreLocation.LocalMachine)
        {
            if (nameType == NameType.SubjectDistinguishedName)
            {
                certificate = X509.LocalMachine.My.SubjectDistinguishedName.Find(name, validOnly: false).FirstOrDefault();
            }
            else if (nameType == NameType.Thumbprint)
            {
                certificate = X509.LocalMachine.My.Thumbprint.Find(name, validOnly: false).FirstOrDefault();
            }
        }
        else
        {
            if (nameType == NameType.SubjectDistinguishedName)
            {
                certificate = X509.CurrentUser.My.SubjectDistinguishedName.Find(name, validOnly: false).FirstOrDefault();
            }
            else if (nameType == NameType.Thumbprint)
            {
                certificate = X509.CurrentUser.My.Thumbprint.Find(name, validOnly: false).FirstOrDefault();
            }
        }

        return certificate;
    }

    internal static string GetMlDsaAlgorithm(X509Certificate2 certificate) => certificate.PublicKey.Oid.Value switch
    {
        Constants.MlDsaOids.MlDsa44 => SecurityAlgorithms.MlDsa44,
        Constants.MlDsaOids.MlDsa65 => SecurityAlgorithms.MlDsa65,
        Constants.MlDsaOids.MlDsa87 => SecurityAlgorithms.MlDsa87,
        _ => null
    };

    internal static string GetMlDsaAlgorithm(SecurityKey key) => key switch
    {
        MlDsaSecurityKey mlDsaKey => mlDsaKey.MLDsa.Algorithm.Name,
        X509SecurityKey x509Key => GetMlDsaAlgorithm(x509Key.Certificate),
        JsonWebKey { Kty: JsonWebAlgorithmsKeyTypes.Akp } jsonWebKey => GetMlDsaAlgorithm(jsonWebKey),
        _ => null
    };

    // RFC 9964 requires alg on an AKP key; pub must then have that parameter set's public key size.
    private static string GetMlDsaAlgorithm(JsonWebKey key)
    {
        var parameterSet = key.Alg switch
        {
            SecurityAlgorithms.MlDsa44 => MLDsaAlgorithm.MLDsa44,
            SecurityAlgorithms.MlDsa65 => MLDsaAlgorithm.MLDsa65,
            SecurityAlgorithms.MlDsa87 => MLDsaAlgorithm.MLDsa87,
            _ => null
        };

        if (parameterSet == null || key.Pub == null) return null;

        try
        {
            return Base64UrlEncoder.DecodeBytes(key.Pub).Length == parameterSet.PublicKeySizeInBytes ? parameterSet.Name : null;
        }
        catch (FormatException)
        {
            // A pub that is not base64url does not match either, and the caller's error then names the key.
            return null;
        }
    }
}

/// <summary>
/// Describes the string so we know what to search for in certificate store
/// </summary>
public enum NameType
{
    /// <summary>
    /// subject distinguished name
    /// </summary>
    SubjectDistinguishedName,

    /// <summary>
    /// thumbprint
    /// </summary>
    Thumbprint
}