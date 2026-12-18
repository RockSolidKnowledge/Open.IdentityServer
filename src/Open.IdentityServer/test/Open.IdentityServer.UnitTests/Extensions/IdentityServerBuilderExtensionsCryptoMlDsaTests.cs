// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Open.IdentityServer.Configuration;
using Open.IdentityServer.Stores;
using Xunit;

namespace Open.IdentityServer.UnitTests.Extensions;

public class IdentityServerBuilderExtensionsCryptoMlDsaTests
{
    private const string NotSupported = "ML-DSA is not supported on this platform (needs OpenSSL 3.5+ or Windows CNG with PQC)";

    [Theory]
    [InlineData("ML-DSA-44")]
    [InlineData("ML-DSA-65")]
    [InlineData("ML-DSA-87")]
    public void AddSigningCredential_with_ml_dsa_key_should_succeed(string algorithm)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var services = new ServiceCollection();
        var builder = new IdentityServerBuilder(services);

        builder.AddSigningCredential(CreateKey(algorithm), algorithm);

        Assert.Contains(services, d => d.ServiceType == typeof(ISigningCredentialStore));
    }

    [Theory]
    [InlineData("ML-DSA-44")]
    [InlineData("ML-DSA-65")]
    [InlineData("ML-DSA-87")]
    public void AddSigningCredential_with_ml_dsa_signing_credentials_should_succeed(string algorithm)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var services = new ServiceCollection();
        var builder = new IdentityServerBuilder(services);

        builder.AddSigningCredential(new SigningCredentials(CreateKey(algorithm), algorithm));

        Assert.Contains(services, d => d.ServiceType == typeof(ISigningCredentialStore));
    }

    [Theory]
    [InlineData("ML-DSA-44", "ML-DSA-65")]
    [InlineData("ML-DSA-65", "ML-DSA-87")]
    [InlineData("ML-DSA-87", "ML-DSA-44")]
    public void AddSigningCredential_with_ml_dsa_key_of_another_parameter_set_should_throw(string keyAlgorithm, string algorithm)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var builder = new IdentityServerBuilder(new ServiceCollection());

        AssertRejectedAsMlDsaMismatch(() => builder.AddSigningCredential(CreateKey(keyAlgorithm), algorithm));
    }

    [Theory]
    [InlineData(SecurityAlgorithms.RsaSha256)]
    [InlineData(SecurityAlgorithms.EcdsaSha256)]
    public void AddSigningCredential_with_ml_dsa_key_and_classical_algorithm_should_throw(string algorithm)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var builder = new IdentityServerBuilder(new ServiceCollection());

        AssertRejectedAsMlDsaMismatch(() => builder.AddSigningCredential(CreateKey("ML-DSA-65"), algorithm));
    }

    [Fact]
    public void AddSigningCredential_with_rsa_key_and_ml_dsa_algorithm_should_throw()
    {
        var builder = new IdentityServerBuilder(new ServiceCollection());

        AssertRejectedAsMlDsaMismatch(() => builder.AddSigningCredential(CryptoHelper.CreateRsaSecurityKey(), "ML-DSA-65"));
    }

    [Fact]
    public void AddSigningCredential_with_ecdsa_key_and_ml_dsa_algorithm_should_throw()
    {
        var builder = new IdentityServerBuilder(new ServiceCollection());
        var key = new ECDsaSecurityKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));

        AssertRejectedAsMlDsaMismatch(() => builder.AddSigningCredential(key, "ML-DSA-65"));
    }

    [Theory]
    [InlineData("ML-DSA-44")]
    [InlineData("ML-DSA-65")]
    [InlineData("ML-DSA-87")]
    public void AddSigningCredential_with_ml_dsa_certificate_should_succeed(string algorithm)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var services = new ServiceCollection();
        var builder = new IdentityServerBuilder(services);

        builder.AddSigningCredential(CreateCertificate(algorithm), algorithm);

        Assert.Contains(services, d => d.ServiceType == typeof(ISigningCredentialStore));
    }

    [Fact]
    public void AddSigningCredential_with_ml_dsa_certificate_of_another_parameter_set_should_throw()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var builder = new IdentityServerBuilder(new ServiceCollection());

        AssertRejectedAsMlDsaMismatch(() => builder.AddSigningCredential(CreateCertificate("ML-DSA-44"), "ML-DSA-65"));
    }

    [Fact]
    public void AddSigningCredential_with_ml_dsa_certificate_and_default_algorithm_should_throw()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var builder = new IdentityServerBuilder(new ServiceCollection());

        // The certificate overload defaults to RS256, which an ML-DSA key cannot sign with.
        AssertRejectedAsMlDsaMismatch(() => builder.AddSigningCredential(CreateCertificate("ML-DSA-65")));
    }

    [Fact]
    public void AddSigningCredential_with_akp_json_web_key_should_succeed()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var services = new ServiceCollection();
        var builder = new IdentityServerBuilder(services);
        var jsonWebKey = JsonWebKeyConverter.ConvertFromSecurityKey(CreateKey("ML-DSA-65"));

        builder.AddSigningCredential(jsonWebKey, "ML-DSA-65");

        Assert.Contains(services, d => d.ServiceType == typeof(ISigningCredentialStore));
    }

    [Fact]
    public void AddSigningCredential_with_akp_json_web_key_of_another_parameter_set_should_throw()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var builder = new IdentityServerBuilder(new ServiceCollection());
        var jsonWebKey = JsonWebKeyConverter.ConvertFromSecurityKey(CreateKey("ML-DSA-44"));

        AssertRejectedAsMlDsaMismatch(() => builder.AddSigningCredential(jsonWebKey, "ML-DSA-65"));
    }

    [Fact]
    public void AddSigningCredential_with_akp_json_web_key_without_alg_and_classical_algorithm_should_throw()
    {
        // An AKP key is an ML-DSA key whether or not it names its parameter set, so it can never sign as RS256.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var builder = new IdentityServerBuilder(new ServiceCollection());
        var jsonWebKey = JsonWebKeyConverter.ConvertFromSecurityKey(CreateKey("ML-DSA-65"));
        jsonWebKey.Alg = null;

        AssertRejectedAsMlDsaMismatch(() => builder.AddSigningCredential(jsonWebKey, SecurityAlgorithms.RsaSha256));
    }

    [Fact]
    public void AddSigningCredential_with_akp_json_web_key_whose_alg_does_not_match_its_key_should_throw()
    {
        // The key is ML-DSA-65 but its alg claims ML-DSA-44; the size of pub gives it away.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var builder = new IdentityServerBuilder(new ServiceCollection());
        var jsonWebKey = JsonWebKeyConverter.ConvertFromSecurityKey(CreateKey("ML-DSA-65"));
        jsonWebKey.Alg = "ML-DSA-44";

        AssertRejectedAsMlDsaMismatch(() => builder.AddSigningCredential(jsonWebKey, "ML-DSA-44"));
    }

    [Fact]
    public void AddSigningCredential_with_akp_json_web_key_without_alg_should_throw()
    {
        // RFC 9964 requires alg on an AKP key, so the parameter set is never guessed.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var builder = new IdentityServerBuilder(new ServiceCollection());
        var jsonWebKey = JsonWebKeyConverter.ConvertFromSecurityKey(CreateKey("ML-DSA-65"));
        jsonWebKey.Alg = null;

        AssertRejectedAsMlDsaMismatch(() => builder.AddSigningCredential(jsonWebKey, "ML-DSA-65"));
    }

    [Fact]
    public void AddSigningCredential_with_akp_json_web_key_whose_pub_is_not_base64url_should_throw()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var builder = new IdentityServerBuilder(new ServiceCollection());
        var jsonWebKey = JsonWebKeyConverter.ConvertFromSecurityKey(CreateKey("ML-DSA-65"));
        jsonWebKey.Pub = "not*base64url!";

        AssertRejectedAsMlDsaMismatch(() => builder.AddSigningCredential(jsonWebKey, "ML-DSA-65"));
    }

    private static void AssertRejectedAsMlDsaMismatch(Action register)
    {
        var exception = Assert.Throws<InvalidOperationException>(register);
        Assert.Equal("Invalid ML-DSA key for signing algorithm", exception.Message);
    }

    private static X509Certificate2 CreateCertificate(string algorithm)
    {
#pragma warning disable SYSLIB5006 // ML-DSA certificates are still experimental in .NET 10.
        var request = new CertificateRequest("CN=ml-dsa", MLDsa.GenerateKey(ParameterSet(algorithm)));
#pragma warning restore SYSLIB5006
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
    }

    private static MlDsaSecurityKey CreateKey(string algorithm) =>
        new(MLDsa.GenerateKey(ParameterSet(algorithm))) { KeyId = Guid.NewGuid().ToString("N") };

    private static MLDsaAlgorithm ParameterSet(string algorithm) => algorithm switch
    {
        "ML-DSA-44" => MLDsaAlgorithm.MLDsa44,
        "ML-DSA-65" => MLDsaAlgorithm.MLDsa65,
        "ML-DSA-87" => MLDsaAlgorithm.MLDsa87,
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm))
    };
}
