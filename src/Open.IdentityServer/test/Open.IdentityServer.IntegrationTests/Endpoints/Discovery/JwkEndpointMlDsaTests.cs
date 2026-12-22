// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

#pragma warning disable SYSLIB5006 // ML-DSA certificates are still experimental in .NET 10; MLDsa itself is not.

using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading.Tasks;
using AwesomeAssertions;
using IdentityServer.IntegrationTests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Open.IdentityServer;
using Open.IdentityServer.Configuration;
using Open.IdentityServer.Models;
using Xunit;
using JsonWebKey = Microsoft.IdentityModel.Tokens.JsonWebKey;

namespace IdentityServer.IntegrationTests.Endpoints.Discovery;

/// <summary>
/// RFC 9964: an ML-DSA public key is published with kty "AKP", the parameter set as alg, and the raw
/// public key, base64url encoded, in pub. The private key ("priv") must never appear.
/// </summary>
public class JwkEndpointMlDsaTests
{
    private const string Category = "Discovery JWK endpoint";
    private const string NotSupported = "ML-DSA is not supported on this platform (needs OpenSSL 3.5+ or Windows CNG with PQC)";

    [Theory]
    [Trait("Category", Category)]
    [InlineData("ML-DSA-44", 1312)]
    [InlineData("ML-DSA-65", 1952)]
    [InlineData("ML-DSA-87", 2592)]
    public async Task Jwks_with_ml_dsa_signing_key_should_publish_akp_key_with_pub(string algorithm, int publicKeyLength)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        using var mlDsa = MLDsa.GenerateKey(ParameterSet(algorithm));
        var key = new MlDsaSecurityKey(mlDsa) { KeyId = "ml-dsa-key" };

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddSigningCredential(key, algorithm);
        pipeline.Initialize();

        var jwk = await GetJwkAsync(pipeline, "ml-dsa-key");

        jwk.GetProperty("kty").GetString().Should().Be("AKP");
        jwk.GetProperty("alg").GetString().Should().Be(algorithm);
        jwk.GetProperty("use").GetString().Should().Be("sig");
        var pub = Base64UrlEncoder.DecodeBytes(jwk.GetProperty("pub").GetString());
        pub.Should().HaveCount(publicKeyLength);
        pub.Should().Equal(mlDsa.ExportMLDsaPublicKey());
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Jwks_with_ml_dsa_signing_key_should_not_publish_private_key()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var key = new MlDsaSecurityKey(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65)) { KeyId = "ml-dsa-key" };

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddSigningCredential(key, "ML-DSA-65");
        pipeline.Initialize();

        var jwk = await GetJwkAsync(pipeline, "ml-dsa-key");

        jwk.TryGetProperty("priv", out _).Should().BeFalse();
        jwk.TryGetProperty("d", out _).Should().BeFalse();
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Jwks_with_ml_dsa_signing_key_should_be_usable_by_identity_model()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var key = new MlDsaSecurityKey(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65)) { KeyId = "ml-dsa-key" };

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddSigningCredential(key, "ML-DSA-65");
        pipeline.Initialize();

        var json = await GetJwksJsonAsync(pipeline);
        var signingKeys = new JsonWebKeySet(json).GetSigningKeys();

        signingKeys.Should().Contain(k => k.KeyId == "ml-dsa-key");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Jwks_with_ml_dsa_certificate_validation_key_should_publish_akp_key_with_pub_and_x5c()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        using var mlDsa = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
        using var certificate = new CertificateRequest("CN=ml-dsa", mlDsa)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
        var key = new X509SecurityKey(certificate, "ml-dsa-cert");

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddValidationKey(new SecurityKeyInfo { Key = key, SigningAlgorithm = "ML-DSA-65" });
        pipeline.Initialize();

        var result = await pipeline.BackChannelClient!.GetAsync(
            IdentityServerPipeline.DiscoveryKeysEndpoint, TestContext.Current.CancellationToken);
        result.IsSuccessStatusCode.Should().BeTrue();

        var jwk = await GetJwkAsync(pipeline, "ml-dsa-cert");
        jwk.GetProperty("kty").GetString().Should().Be("AKP");
        jwk.GetProperty("alg").GetString().Should().Be("ML-DSA-65");
        Base64UrlEncoder.DecodeBytes(jwk.GetProperty("pub").GetString()).Should().Equal(mlDsa.ExportMLDsaPublicKey());
        jwk.GetProperty("x5c").EnumerateArray().Single().GetString()
            .Should().Be(Convert.ToBase64String(certificate.RawData));
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Jwks_with_akp_json_web_key_validation_key_should_publish_pub_and_certificate_chain()
    {
        // A JsonWebKey needs no ML-DSA support to be published, so this runs on every platform.
        var pub = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(1952));
        var key = new JsonWebKey($$"""{"kty":"AKP","alg":"ML-DSA-65","kid":"akp-key","use":"sig","pub":"{{pub}}","x5t":"thumbprint","x5c":["Y2VydA"]}""");

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddValidationKey(new SecurityKeyInfo { Key = key, SigningAlgorithm = "ML-DSA-65" });
        pipeline.Initialize();

        var jwk = await GetJwkAsync(pipeline, "akp-key");

        jwk.GetProperty("kty").GetString().Should().Be("AKP");
        jwk.GetProperty("pub").GetString().Should().Be(pub);
        jwk.GetProperty("x5t").GetString().Should().Be("thumbprint");
        jwk.GetProperty("x5c").EnumerateArray().Single().GetString().Should().Be("Y2VydA");
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData("wrong size")]
    [InlineData("not base64url")]
    [InlineData("missing")]
    public async Task Jwks_should_fail_for_ml_dsa_akp_json_web_key_whose_pub_does_not_match_its_alg(string pubCase)
    {
        // Validation keys are not checked at registration, so the JWKS is the last place to catch an ML-DSA-87 key
        // whose pub has the ML-DSA-65 size, cannot be decoded, or is missing. The exception names the key.
        // Runs on every platform.
        var pub = pubCase switch
        {
            "wrong size" => ",\"pub\":\"" + Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(1952)) + "\"",
            "not base64url" => ",\"pub\":\"not*base64url!\"",
            _ => ""
        };
        var key = new JsonWebKey($$"""{"kty":"AKP","alg":"ML-DSA-87","kid":"akp-key","use":"sig"{{pub}}}""");

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddValidationKey(new SecurityKeyInfo { Key = key, SigningAlgorithm = "ML-DSA-87" });
        pipeline.Initialize();

        // The in-memory test server rethrows what a real host turns into a 500.
        var act = () => GetJwksJsonAsync(pipeline);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*akp-key*");
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(",\"alg\":\"SLH-DSA-SHA2-128s\"")]
    [InlineData("")]
    public async Task Jwks_should_publish_akp_json_web_key_without_ml_dsa_alg_as_before(string alg)
    {
        // An AKP key that is not ML-DSA goes through the existing JsonWebKey branch, as it did before ML-DSA support.
        var key = new JsonWebKey($$"""{"kty":"AKP","kid":"akp-key","use":"sig","pub":"AAAA"{{alg}}}""");

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddValidationKey(new SecurityKeyInfo { Key = key, SigningAlgorithm = "RS256" });
        pipeline.Initialize();

        var jwk = await GetJwkAsync(pipeline, "akp-key");

        jwk.GetProperty("kty").GetString().Should().Be("AKP");
        jwk.TryGetProperty("pub", out _).Should().BeFalse("the existing branch never published pub");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Jwks_with_ml_dsa_key_should_keep_existing_rsa_key()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var key = new MlDsaSecurityKey(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65)) { KeyId = "ml-dsa-key" };

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddSigningCredential(key, "ML-DSA-65");
        pipeline.Initialize();

        var jwks = new JsonWebKeySet(await GetJwksJsonAsync(pipeline));

        jwks.Keys.Should().Contain(k => k.Kty == "RSA" && k.Alg == SecurityAlgorithms.RsaSha256);
        jwks.Keys.Should().Contain(k => k.KeyId == "ml-dsa-key" && k.Alg == "ML-DSA-65");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Discovery_with_ml_dsa_signing_key_should_list_algorithm_for_id_tokens()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var key = new MlDsaSecurityKey(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65)) { KeyId = "ml-dsa-key" };

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddSigningCredential(key, "ML-DSA-65");
        pipeline.Initialize();

        var json = await pipeline.BackChannelClient!.GetStringAsync(
            IdentityServerPipeline.DiscoveryEndpoint, TestContext.Current.CancellationToken);
        var algorithms = JsonElement.Parse(json).GetProperty("id_token_signing_alg_values_supported")
            .EnumerateArray().Select(a => a.GetString()).ToArray();

        algorithms.Should().Contain(["RS256", "ML-DSA-65"]);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Jwks_with_ml_dsa_certificate_registered_with_default_algorithm_should_not_publish_rs256()
    {
        // In RFC 9964 the alg names the parameter set. AddValidationKey(certificate) defaults to RS256, which would
        // publish an AKP key no library can use; the JWKS takes the parameter set from the key instead.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        using var mlDsa = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
        using var certificate = new CertificateRequest("CN=ml-dsa", mlDsa)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddValidationKey(certificate);
        pipeline.Initialize();

        var akpKeys = await GetAkpKeysAsync(pipeline);
        akpKeys.Should().ContainSingle().Which.GetProperty("alg").GetString().Should().Be("ML-DSA-65");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Jwks_with_ml_dsa_key_registered_under_another_parameter_set_should_publish_the_key_parameter_set()
    {
        // The JWKS takes the parameter set from the key: a 1,312-byte ML-DSA-44 key is never published as ML-DSA-87.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var key = new MlDsaSecurityKey(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa44)) { KeyId = "ml-dsa-key" };

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddValidationKey(new SecurityKeyInfo { Key = key, SigningAlgorithm = "ML-DSA-87" });
        pipeline.Initialize();

        var akpKeys = await GetAkpKeysAsync(pipeline);
        akpKeys.Should().ContainSingle().Which.GetProperty("alg").GetString().Should().Be("ML-DSA-44");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Jwks_with_ml_dsa_certificate_signing_credential_should_publish_akp_key()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        using var mlDsa = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
        using var certificate = new CertificateRequest("CN=ml-dsa", mlDsa)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddSigningCredential(certificate, "ML-DSA-65");
        pipeline.Initialize();

        var akpKeys = await GetAkpKeysAsync(pipeline);
        var jwk = akpKeys.Should().ContainSingle().Subject;
        jwk.GetProperty("alg").GetString().Should().Be("ML-DSA-65");
        Base64UrlEncoder.DecodeBytes(jwk.GetProperty("pub").GetString()).Should().Equal(mlDsa.ExportMLDsaPublicKey());
        jwk.TryGetProperty("priv", out _).Should().BeFalse();
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Jwks_with_ml_dsa_certificate_validation_key_should_publish_akp_key_without_platform_support()
    {
        // A checked-in ML-DSA-65 certificate (public part only, made with OpenSSL 3.5), so this runs on every platform,
        // including those where MLDsa.IsSupported is false: the JWKS reads the parameter set from the OID and pub from
        // the subject public key, and never needs ML-DSA support.
        using var certificate = X509CertificateLoader.LoadCertificateFromFile(
            Path.Combine(AppContext.BaseDirectory, "identityserver_testing_mldsa65.cer"));
        var key = new X509SecurityKey(certificate, "ml-dsa-fixture");

        var pipeline = new IdentityServerPipeline();
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddValidationKey(new SecurityKeyInfo { Key = key, SigningAlgorithm = "ML-DSA-65" });
        pipeline.Initialize();

        var jwk = await GetJwkAsync(pipeline, "ml-dsa-fixture");

        jwk.GetProperty("kty").GetString().Should().Be("AKP");
        jwk.GetProperty("alg").GetString().Should().Be("ML-DSA-65");
        var pub = Base64UrlEncoder.DecodeBytes(jwk.GetProperty("pub").GetString());
        pub.Should().HaveCount(1952);
        Convert.ToHexString(certificate.RawData).Should().Contain(Convert.ToHexString(pub), "pub is the certificate's public key");
        jwk.GetProperty("x5c").EnumerateArray().Single().GetString().Should().Be(Convert.ToBase64String(certificate.RawData));
    }

    private static async Task<JsonElement[]> GetAkpKeysAsync(IdentityServerPipeline pipeline) =>
        JsonElement.Parse(await GetJwksJsonAsync(pipeline)).GetProperty("keys").EnumerateArray()
            .Where(k => k.GetProperty("kty").GetString() == "AKP").ToArray();

    private static async Task<string> GetJwksJsonAsync(IdentityServerPipeline pipeline) =>
        await pipeline.BackChannelClient!.GetStringAsync(
            IdentityServerPipeline.DiscoveryKeysEndpoint, TestContext.Current.CancellationToken);

    private static async Task<JsonElement> GetJwkAsync(IdentityServerPipeline pipeline, string keyId)
    {
        var keys = JsonElement.Parse(await GetJwksJsonAsync(pipeline)).GetProperty("keys").EnumerateArray();
        var matches = keys.Where(k => k.TryGetProperty("kid", out var kid) && kid.GetString() == keyId).ToArray();
        matches.Should().ContainSingle($"the JWKS should publish key {keyId}");

        return matches[0];
    }

    private static MLDsaAlgorithm ParameterSet(string algorithm) => algorithm switch
    {
        "ML-DSA-44" => MLDsaAlgorithm.MLDsa44,
        "ML-DSA-65" => MLDsaAlgorithm.MLDsa65,
        "ML-DSA-87" => MLDsaAlgorithm.MLDsa87,
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm))
    };
}
