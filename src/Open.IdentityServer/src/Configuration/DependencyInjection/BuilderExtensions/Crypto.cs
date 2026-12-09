// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Modified by Rock Solid Knowledge Ltd. Copyright in modifications 2026, Rock Solid Knowledge Ltd.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using Open.IdentityServer;
using Open.IdentityServer.Configuration;
using Open.IdentityServer.Models;
using Open.IdentityServer.Stores;
using Microsoft.IdentityModel.Tokens;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Open.IdentityServer.DataProtection;
using JsonWebKey = Microsoft.IdentityModel.Tokens.JsonWebKey;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Builder extension methods for registering crypto services
/// </summary>
public static class IdentityServerBuilderExtensionsCrypto
{
    /// <summary>
    /// Sets the signing credential.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="credential">The credential.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddSigningCredential(this IIdentityServerBuilder builder, SigningCredentials credential)
    {
        if (!(credential.Key is AsymmetricSecurityKey
              || credential.Key is IdentityModel.Tokens.JsonWebKey && ((IdentityModel.Tokens.JsonWebKey)credential.Key).HasPrivateKey))
        {
            throw new InvalidOperationException("Signing key is not asymmetric");
        }

        if (!IdentityServerConstants.SupportedSigningAlgorithms.Contains(credential.Algorithm, StringComparer.Ordinal))
        {
            throw new InvalidOperationException($"Signing algorithm {credential.Algorithm} is not supported.");
        }

        if (credential.Key is ECDsaSecurityKey key && !CryptoHelper.IsValidCurveForAlgorithm(key, credential.Algorithm))
        {
            throw new InvalidOperationException("Invalid curve for signing algorithm");
        }

        if (credential.Key is IdentityModel.Tokens.JsonWebKey jsonWebKey)
        {
            if (jsonWebKey.Kty == JsonWebAlgorithmsKeyTypes.EllipticCurve && !CryptoHelper.IsValidCrvValueForAlgorithm(jsonWebKey.Crv))
                throw new InvalidOperationException("Invalid crv value for signing algorithm");
        }

        if (!CryptoHelper.IsValidMlDsaKeyForAlgorithm(credential.Key, credential.Algorithm))
        {
            throw new InvalidOperationException("Invalid ML-DSA key for signing algorithm");
        }

        builder.Services.AddSingleton<ISigningCredentialStore>(new InMemorySigningCredentialsStore(credential));

        var keyInfo = new SecurityKeyInfo
        {
            Key = credential.Key,
            SigningAlgorithm = credential.Algorithm
        };

        builder.Services.AddSingleton<IValidationKeysStore>(new InMemoryValidationKeysStore(new[] { keyInfo }));

        return builder;
    }

    /// <summary>
    /// Sets the signing credential.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="certificate">The certificate.</param>
    /// <param name="signingAlgorithm">The signing algorithm (defaults to RS256)</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="certificate"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">X509 certificate does not have a private key.</exception>
    public static IIdentityServerBuilder AddSigningCredential(this IIdentityServerBuilder builder, X509Certificate2 certificate, string signingAlgorithm = SecurityAlgorithms.RsaSha256)
    {
        if (certificate == null) throw new ArgumentNullException(nameof(certificate));

        if (!certificate.HasPrivateKey)
        {
            throw new InvalidOperationException("X509 certificate does not have a private key.");
        }

        // add signing algorithm name to key ID to allow using the same key for two different algorithms (e.g. RS256 and PS56);
        var key = new X509SecurityKey(certificate);
        key.KeyId += signingAlgorithm;

        var credential = new SigningCredentials(key, signingAlgorithm);
        return builder.AddSigningCredential(credential);
    }

    /// <summary>
    /// Sets the signing credential.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="name">The name.</param>
    /// <param name="location">The location.</param>
    /// <param name="nameType">Name parameter can be either a distinguished name or a thumbprint</param>
    /// <param name="signingAlgorithm">The signing algorithm (defaults to RS256)</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    /// <exception cref="InvalidOperationException">certificate: '{name}'</exception>
    public static IIdentityServerBuilder AddSigningCredential(
        this IIdentityServerBuilder builder,
        string name,
        StoreLocation location = StoreLocation.LocalMachine,
        NameType nameType = NameType.SubjectDistinguishedName,
        string signingAlgorithm = SecurityAlgorithms.RsaSha256)
    {
        var certificate = CryptoHelper.FindCertificate(name, location, nameType);
        if (certificate == null) throw new InvalidOperationException($"certificate: '{name}' not found in certificate store");

        return builder.AddSigningCredential(certificate, signingAlgorithm);
    }

    /// <summary>
    /// Sets the signing credential.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="key">The key.</param>
    /// <param name="signingAlgorithm">The signing algorithm</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddSigningCredential(this IIdentityServerBuilder builder, SecurityKey key, string signingAlgorithm)
    {
        var credential = new SigningCredentials(key, signingAlgorithm);
        return builder.AddSigningCredential(credential);
    }

    /// <summary>
    /// Sets an RSA-based signing credential.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="key">The RSA key.</param>
    /// <param name="signingAlgorithm">The signing algorithm</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddSigningCredential(this IIdentityServerBuilder builder, RsaSecurityKey key, IdentityServerConstants.RsaSigningAlgorithm signingAlgorithm)
    {
        var credential = new SigningCredentials(key, CryptoHelper.GetRsaSigningAlgorithmValue(signingAlgorithm));
        return builder.AddSigningCredential(credential);
    }

    /// <summary>
    /// Sets an ECDsa-based signing credential.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="key">The ECDsa key.</param>
    /// <param name="signingAlgorithm">The signing algorithm</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddSigningCredential(this IIdentityServerBuilder builder, ECDsaSecurityKey key, IdentityServerConstants.ECDsaSigningAlgorithm signingAlgorithm)
    {
        var credential = new SigningCredentials(key, CryptoHelper.GetECDsaSigningAlgorithmValue(signingAlgorithm));
        return builder.AddSigningCredential(credential);
    }

    /// <summary>
    /// Sets the temporary signing credential.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="persistKey">Specifies if the temporary key should be persisted to disk.</param>
    /// <param name="filename">The filename.</param>
    /// <param name="signingAlgorithm">The signing algorithm (defaults to RS256)</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddDeveloperSigningCredential(
        this IIdentityServerBuilder builder,
        bool persistKey = true,
        string filename = null,
        IdentityServerConstants.RsaSigningAlgorithm signingAlgorithm = IdentityServerConstants.RsaSigningAlgorithm.RS256)
    {
        if (filename == null)
        {
            filename = Path.Combine(Directory.GetCurrentDirectory(), "tempkey.jwk");
        }

        if (File.Exists(filename))
        {
            var json = File.ReadAllText(filename);
            var jwk = new JsonWebKey(json);

            return builder.AddSigningCredential(jwk, jwk.Alg);
        }
        else
        {
            var key = CryptoHelper.CreateRsaSecurityKey();
            var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(key);
            jwk.Alg = signingAlgorithm.ToString();

            if (persistKey)
            {
                File.WriteAllText(filename, JsonSerializer.Serialize(jwk));
            }

            return builder.AddSigningCredential(key, signingAlgorithm);
        }
    }

    /// <summary>
    /// Adds the validation keys.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="keys">The keys.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddValidationKey(this IIdentityServerBuilder builder, params SecurityKeyInfo[] keys)
    {
        builder.Services.AddSingleton<IValidationKeysStore>(new InMemoryValidationKeysStore(keys));

        return builder;
    }

    /// <summary>
    /// Adds an RSA-based validation key.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="key">The RSA key</param>
    /// <param name="signingAlgorithm">The RSA-based signing algorithm</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddValidationKey(
        this IIdentityServerBuilder builder,
        RsaSecurityKey key,
        IdentityServerConstants.RsaSigningAlgorithm signingAlgorithm = IdentityServerConstants.RsaSigningAlgorithm.RS256)
    {
        var keyInfo = new SecurityKeyInfo
        {
            Key = key,
            SigningAlgorithm = CryptoHelper.GetRsaSigningAlgorithmValue(signingAlgorithm)
        };

        return builder.AddValidationKey(keyInfo);
    }

    /// <summary>
    /// Adds an ECDSA-based validation key.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="key">The ECDSA key</param>
    /// <param name="signingAlgorithm">The ECDSA-based signing algorithm</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddValidationKey(
        this IIdentityServerBuilder builder,
        ECDsaSecurityKey key,
        IdentityServerConstants.ECDsaSigningAlgorithm signingAlgorithm = IdentityServerConstants.ECDsaSigningAlgorithm.ES256)
    {
        var keyInfo = new SecurityKeyInfo
        {
            Key = key,
            SigningAlgorithm = CryptoHelper.GetECDsaSigningAlgorithmValue(signingAlgorithm)
        };

        return builder.AddValidationKey(keyInfo);
    }

    /// <summary>
    /// Adds the validation key.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="certificate">The certificate.</param>
    /// <param name="signingAlgorithm">The signing algorithm</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="certificate"/> is <see langword="null"/>.</exception>
    public static IIdentityServerBuilder AddValidationKey(
        this IIdentityServerBuilder builder,
        X509Certificate2 certificate,
        string signingAlgorithm = SecurityAlgorithms.RsaSha256)
    {
        if (certificate == null) throw new ArgumentNullException(nameof(certificate));

        // add signing algorithm name to key ID to allow using the same key for two different algorithms (e.g. RS256 and PS56);
        var key = new X509SecurityKey(certificate);
        key.KeyId += signingAlgorithm;
            
        var keyInfo = new SecurityKeyInfo
        {
            Key = key,
            SigningAlgorithm = signingAlgorithm
        };

        return builder.AddValidationKey(keyInfo);
    }

    /// <summary>
    /// Adds the validation key from the certificate store.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="name">The name.</param>
    /// <param name="location">The location.</param>
    /// <param name="nameType">Name parameter can be either a distinguished name or a thumbprint</param>
    /// <param name="signingAlgorithm">The signing algorithm</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddValidationKey(
        this IIdentityServerBuilder builder,
        string name,
        StoreLocation location = StoreLocation.LocalMachine,
        NameType nameType = NameType.SubjectDistinguishedName,
        string signingAlgorithm = SecurityAlgorithms.RsaSha256)
    {
        var certificate = CryptoHelper.FindCertificate(name, location, nameType);
        if (certificate == null) throw new InvalidOperationException($"certificate: '{name}' not found in certificate store");

        return builder.AddValidationKey(certificate, signingAlgorithm);
    }

    /// <summary>
    /// Add the signing and validation key stores that target the IdentityServer compatibility key stores.
    /// This will use existing keys in the table, not generate new keys.
    /// Key lifetime can be configured in the <see cref="CompatibilityKeyStoreOptions"/> class, default expiry is 90 days.
    /// 
    /// The order of registration matters with compatibility store; if called before any other <see cref="ISigningCredentialStore"/>
    /// registration and a valid signing key is present in the DB, it will be used by default. If any other <see cref="ISigningCredentialStore"/>
    /// implementation is registered before this, that will be used by default.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="configure">Action to configure compatibility key store options</param>
    /// <returns></returns>
    public static IIdentityServerBuilder AddCompatibilityKeyStores(this IIdentityServerBuilder builder, Action<CompatibilityKeyStoreOptions> configure = null)
    {
        var options = new CompatibilityKeyStoreOptions();
        configure?.Invoke(options);
        
        builder.Services.AddSingleton(options);
        builder.Services.AddTransient<DataProtectedIdentityServerKeyMaterialConverter>();
        builder.Services.AddScoped<IValidationKeysStore, IdentityServerValidationKeysStore>();

        builder.Services.AddScoped<IIdentityServerSigningCredentialStoreFactory, IdentityServerSigningCredentialStoreFactory>();

        foreach (var supportedAlg in options.SupportedAlgorithms)
        {
            builder.Services.AddScoped<ISigningCredentialStore>(sp =>
            {
                IIdentityServerSigningCredentialStoreFactory factory = sp.GetRequiredService<IIdentityServerSigningCredentialStoreFactory>();

                return factory.Create(supportedAlg);
            });
        }

        return builder;
    }
}