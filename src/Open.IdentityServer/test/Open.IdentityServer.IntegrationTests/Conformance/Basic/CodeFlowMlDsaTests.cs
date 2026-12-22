// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net.Http;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using AwesomeAssertions;
using IdentityServer.IntegrationTests.Common;
using IdentityServer.IntegrationTests.Utility;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Open.IdentityServer;
using Open.IdentityServer.Configuration;
using Open.IdentityServer.Models;
using Open.IdentityServer.Test;
using Xunit;

namespace IdentityServer.IntegrationTests.Conformance.Basic;

/// <summary>
/// An id token signed with ML-DSA verifies against the published JWKS. From the token endpoint it carries no at_hash
/// or s_hash: OpenID Connect makes them optional there (Core 3.1.3.6 and 3.3.3.6), and Microsoft.IdentityModel cannot
/// compute the draft SHAKE256 hash yet. Everything else about the id token stays the same.
/// </summary>
public class CodeFlowMlDsaTests
{
    private const string Category = "Conformance.Basic.CodeFlowMlDsaTests";
    private const string NotSupported = "ML-DSA is not supported on this platform (needs OpenSSL 3.5+ or Windows CNG with PQC)";
    private const string MlDsaClient = "ml_dsa.client";
    private const string RsaClient = "rsa.client";
    private const string ApiClient = "api.client";
    private const string MlDsaApi = "ml_dsa.api";
    private const string RedirectUri = "https://client/callback";
    private const string PostLogoutRedirectUri = "https://client/signout-callback";

    [Theory]
    [Trait("Category", Category)]
    [InlineData("ML-DSA-44")]
    [InlineData("ML-DSA-65")]
    [InlineData("ML-DSA-87")]
    public async Task Code_flow_id_token_for_ml_dsa_client_should_be_signed_with_ml_dsa(string algorithm)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(algorithm);

        var tokens = await RunCodeFlowAsync(pipeline, MlDsaClient, state: "state");

        var idToken = new JwtSecurityToken(tokens.IdentityToken);
        idToken.Header.Alg.Should().Be(algorithm);
        idToken.Header.Kid.Should().Be("ml-dsa-key");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Code_flow_id_token_for_ml_dsa_client_should_verify_against_jwks()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline("ML-DSA-65");

        var tokens = await RunCodeFlowAsync(pipeline, MlDsaClient, state: "state");

        var result = await ValidateAgainstJwksAsync(pipeline, tokens.IdentityToken, MlDsaClient, "ML-DSA-65");

        result.IsValid.Should().BeTrue(result.Exception?.Message);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Code_flow_id_token_for_ml_dsa_client_should_not_contain_hash_claims()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline("ML-DSA-65");

        // A state makes the authorize endpoint compute s_hash, so this covers that path as well as the token endpoint.
        var tokens = await RunCodeFlowAsync(pipeline, MlDsaClient, state: "state");

        var claims = new JwtSecurityToken(tokens.IdentityToken).Claims.Select(c => c.Type).ToArray();
        claims.Should().NotContain(JwtClaimTypes.AccessTokenHash);
        claims.Should().NotContain(JwtClaimTypes.StateHash);
        claims.Should().Contain([JwtClaimTypes.Subject, JwtClaimTypes.Nonce, JwtClaimTypes.IssuedAt]);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Refreshed_id_token_for_ml_dsa_client_should_not_contain_at_hash()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline("ML-DSA-65");
        var tokens = await RunCodeFlowAsync(pipeline, MlDsaClient, state: null);

        var refreshed = await new HttpClient(new MessageHandlerWrapper(pipeline.Handler!)).RequestRefreshTokenAsync(new RefreshTokenRequest
        {
            Address = IdentityServerPipeline.TokenEndpoint,
            ClientId = MlDsaClient,
            ClientSecret = "secret",
            RefreshToken = tokens.RefreshToken
        }, TestContext.Current.CancellationToken);

        refreshed.IsError.Should().BeFalse(refreshed.Error);
        var idToken = new JwtSecurityToken(refreshed.IdentityToken);
        idToken.Header.Alg.Should().Be("ML-DSA-65");
        idToken.Claims.Should().NotContain(c => c.Type == JwtClaimTypes.AccessTokenHash);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Code_flow_id_token_for_rsa_client_should_keep_hash_claims_when_ml_dsa_key_is_configured()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline("ML-DSA-65");

        var tokens = await RunCodeFlowAsync(pipeline, RsaClient, state: "state");

        var idToken = new JwtSecurityToken(tokens.IdentityToken);
        idToken.Header.Alg.Should().Be(SecurityAlgorithms.RsaSha256);
        idToken.Claims.Should().Contain(c => c.Type == JwtClaimTypes.AccessTokenHash);
        idToken.Claims.Should().Contain(c => c.Type == JwtClaimTypes.StateHash
            && c.Value == CryptoHelper.CreateHashClaimValue("state", SecurityAlgorithms.RsaSha256));
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Access_token_should_keep_its_own_algorithm_when_id_token_uses_ml_dsa()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline("ML-DSA-65");

        var tokens = await RunCodeFlowAsync(pipeline, MlDsaClient, state: null);

        // The client's id token algorithm says nothing about access tokens: the API resource decides those.
        new JwtSecurityToken(tokens.AccessToken).Header.Alg.Should().Be(SecurityAlgorithms.RsaSha256);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Code_flow_id_token_signed_with_ml_dsa_certificate_should_verify_against_jwks()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline("ML-DSA-65", useCertificate: true);

        var tokens = await RunCodeFlowAsync(pipeline, MlDsaClient, state: "state");

        new JwtSecurityToken(tokens.IdentityToken).Header.Alg.Should().Be("ML-DSA-65");
        var result = await ValidateAgainstJwksAsync(pipeline, tokens.IdentityToken, MlDsaClient, "ML-DSA-65");
        result.IsValid.Should().BeTrue(result.Exception?.Message);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Code_flow_id_token_signed_with_akp_json_web_key_should_verify_against_jwks()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline("ML-DSA-65", KeyKind.JsonWebKey);

        var tokens = await RunCodeFlowAsync(pipeline, MlDsaClient, state: "state");

        new JwtSecurityToken(tokens.IdentityToken).Header.Alg.Should().Be("ML-DSA-65");
        var result = await ValidateAgainstJwksAsync(pipeline, tokens.IdentityToken, MlDsaClient, "ML-DSA-65");
        result.IsValid.Should().BeTrue(result.Exception?.Message);
        var jwks = await pipeline.BackChannelClient!.GetStringAsync(
            IdentityServerPipeline.DiscoveryKeysEndpoint, TestContext.Current.CancellationToken);
        jwks.Should().NotContain("\"priv\"", "the private key of a JsonWebKey signing credential must never be published");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Access_token_for_ml_dsa_api_resource_should_be_signed_with_ml_dsa()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline("ML-DSA-65");

        var tokens = await RequestApiTokenAsync(pipeline);

        new JwtSecurityToken(tokens.AccessToken).Header.Alg.Should().Be("ML-DSA-65");
        var result = await ValidateAgainstJwksAsync(pipeline, tokens.AccessToken, MlDsaApi, "ML-DSA-65");
        result.IsValid.Should().BeTrue(result.Exception?.Message);
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(KeyKind.MlDsaSecurityKey)]
    [InlineData(KeyKind.Certificate)]
    [InlineData(KeyKind.JsonWebKey)]
    public async Task Ml_dsa_id_token_should_be_accepted_as_id_token_hint_at_end_session(KeyKind keyKind)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline("ML-DSA-65", keyKind);
        var tokens = await RunCodeFlowAsync(pipeline, MlDsaClient, state: null);

        pipeline.BrowserClient!.AllowAutoRedirect = true;
        await pipeline.BrowserClient.GetAsync(IdentityServerPipeline.EndSessionEndpoint
            + "?id_token_hint=" + tokens.IdentityToken
            + "&post_logout_redirect_uri=" + Uri.EscapeDataString(PostLogoutRedirectUri),
            TestContext.Current.CancellationToken);

        pipeline.LogoutWasCalled.Should().BeTrue();
        pipeline.LogoutRequest!.ClientId.Should().Be(MlDsaClient, "the id_token_hint should validate");
        pipeline.LogoutRequest.PostLogoutRedirectUri.Should().Be(PostLogoutRedirectUri);
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(KeyKind.MlDsaSecurityKey)]
    [InlineData(KeyKind.Certificate)]
    [InlineData(KeyKind.JsonWebKey)]
    public async Task Access_token_for_ml_dsa_api_resource_should_be_active_at_introspection(KeyKind keyKind)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline("ML-DSA-65", keyKind);
        var tokens = await RequestApiTokenAsync(pipeline);

        var introspection = await new HttpClient(new MessageHandlerWrapper(pipeline.Handler!)).IntrospectTokenAsync(new TokenIntrospectionRequest
        {
            Address = IdentityServerPipeline.IntrospectionEndpoint,
            ClientId = MlDsaApi,
            ClientSecret = "secret",
            Token = tokens.AccessToken
        }, TestContext.Current.CancellationToken);

        introspection.IsError.Should().BeFalse(introspection.Error);
        introspection.IsActive.Should().BeTrue();
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Code_flow_id_token_signed_with_ml_dsa_should_pass_the_dotnet_protocol_validator()
    {
        // The reason the token endpoint leaves the hash claims out: the validator ASP.NET Core uses cannot compute the
        // draft SHAKE256 hash yet and rejects an ML-DSA id token that carries at_hash.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline("ML-DSA-65");
        var tokens = await RunCodeFlowAsync(pipeline, MlDsaClient, state: "state", nonce: "nonce");

        var validator = new Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectProtocolValidator
        {
            RequireStateValidation = false,
            RequireTimeStampInNonce = false
        };
        var act = () => validator.ValidateTokenResponse(new Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectProtocolValidationContext
        {
            ValidatedIdToken = new JwtSecurityToken(tokens.IdentityToken),
            ProtocolMessage = new Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectMessage
            {
                IdToken = tokens.IdentityToken,
                AccessToken = tokens.AccessToken
            },
            Nonce = "nonce"
        });

        act.Should().NotThrow();
    }

    private static async Task<TokenResponse> RequestApiTokenAsync(IdentityServerPipeline pipeline)
    {
        var tokens = await new HttpClient(new MessageHandlerWrapper(pipeline.Handler!)).RequestClientCredentialsTokenAsync(new ClientCredentialsTokenRequest
        {
            Address = IdentityServerPipeline.TokenEndpoint,
            ClientId = ApiClient,
            ClientSecret = "secret",
            Scope = MlDsaApi
        }, TestContext.Current.CancellationToken);

        tokens.IsError.Should().BeFalse(tokens.Error);
        return tokens;
    }

    private static async Task<TokenValidationResult> ValidateAgainstJwksAsync(
        IdentityServerPipeline pipeline, string token, string audience, string algorithm)
    {
        var jwks = new JsonWebKeySet(await pipeline.BackChannelClient!.GetStringAsync(
            IdentityServerPipeline.DiscoveryKeysEndpoint, TestContext.Current.CancellationToken));

        return await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = IdentityServerPipeline.BaseUrl,
            ValidAudience = audience,
            IssuerSigningKeys = jwks.GetSigningKeys(),
            ValidAlgorithms = [algorithm]
        });
    }

    public enum KeyKind
    {
        MlDsaSecurityKey,
        Certificate,
        JsonWebKey
    }

    private static IdentityServerPipeline CreatePipeline(string algorithm, bool useCertificate = false) =>
        CreatePipeline(algorithm, useCertificate ? KeyKind.Certificate : KeyKind.MlDsaSecurityKey);

    private static IdentityServerPipeline CreatePipeline(string algorithm, KeyKind keyKind)
    {
        var mlDsa = MLDsa.GenerateKey(algorithm switch
        {
            "ML-DSA-44" => MLDsaAlgorithm.MLDsa44,
            "ML-DSA-65" => MLDsaAlgorithm.MLDsa65,
            "ML-DSA-87" => MLDsaAlgorithm.MLDsa87,
            _ => throw new ArgumentOutOfRangeException(nameof(algorithm))
        });
#pragma warning disable SYSLIB5006 // ML-DSA certificates are still experimental in .NET 10.
        SecurityKey key = keyKind switch
        {
            KeyKind.Certificate => new X509SecurityKey(new CertificateRequest("CN=ml-dsa", mlDsa)
                .CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1)), "ml-dsa-key"),
            KeyKind.JsonWebKey => JsonWebKeyConverter.ConvertFromSecurityKey(new MlDsaSecurityKey(mlDsa) { KeyId = "ml-dsa-key" }),
            _ => new MlDsaSecurityKey(mlDsa) { KeyId = "ml-dsa-key" }
        };
#pragma warning restore SYSLIB5006

        var pipeline = new IdentityServerPipeline();
        pipeline.IdentityScopes.Add(new IdentityResources.OpenId());
        pipeline.Clients.Add(CodeClient(MlDsaClient, algorithm));
        pipeline.Clients.Add(CodeClient(RsaClient));
        pipeline.Clients.Add(new Client
        {
            ClientId = ApiClient,
            ClientSecrets = new List<Secret> { new("secret".Sha256()) },
            AllowedGrantTypes = GrantTypes.ClientCredentials,
            AllowedScopes = { MlDsaApi }
        });
        pipeline.ApiScopes.Add(new ApiScope(MlDsaApi));
        pipeline.ApiResources.Add(new ApiResource(MlDsaApi)
        {
            Scopes = { MlDsaApi },
            ApiSecrets = { new Secret("secret".Sha256()) },
            AllowedAccessTokenSigningAlgorithms = { algorithm }
        });
        pipeline.Users.Add(new TestUser
        {
            SubjectId = "bob",
            Username = "bob",
            Claims = [new Claim("name", "Bob Loblaw")]
        });
        pipeline.OnPostConfigureServices += services =>
            services.AddIdentityServerBuilder().AddSigningCredential(key, algorithm);
        pipeline.Initialize();

        return pipeline;
    }

    private static Client CodeClient(string clientId, params string[] identityTokenAlgorithms)
    {
        var client = new Client
        {
            ClientId = clientId,
            ClientSecrets = new List<Secret> { new("secret".Sha256()) },
            AllowedGrantTypes = GrantTypes.Code,
            AllowedScopes = { "openid" },
            AllowOfflineAccess = true,
            RequireConsent = false,
            RequirePkce = false,
            RedirectUris = { RedirectUri },
            PostLogoutRedirectUris = { PostLogoutRedirectUri }
        };

        foreach (var algorithm in identityTokenAlgorithms)
        {
            client.AllowedIdentityTokenSigningAlgorithms.Add(algorithm);
        }

        return client;
    }

    private static async Task<TokenResponse> RunCodeFlowAsync(IdentityServerPipeline pipeline, string clientId, string state, string nonce = null)
    {
        await pipeline.LoginAsync("bob");
        pipeline.BrowserClient!.AllowAutoRedirect = false;

        var url = pipeline.CreateAuthorizeUrl(
            clientId: clientId,
            responseType: "code",
            scope: "openid offline_access",
            redirectUri: RedirectUri,
            state: state,
            nonce: nonce ?? Guid.NewGuid().ToString());
        var response = await pipeline.BrowserClient.GetAsync(url, TestContext.Current.CancellationToken);
        var authorization = pipeline.ParseAuthorizationResponseUrl(response.Headers.Location!.ToString());
        authorization.IsError.Should().BeFalse(authorization.Error);

        var tokens = await new HttpClient(new MessageHandlerWrapper(pipeline.Handler!)).RequestAuthorizationCodeTokenAsync(new AuthorizationCodeTokenRequest
        {
            Address = IdentityServerPipeline.TokenEndpoint,
            ClientId = clientId,
            ClientSecret = "secret",
            Code = authorization.Code,
            RedirectUri = RedirectUri
        }, TestContext.Current.CancellationToken);

        tokens.IsError.Should().BeFalse(tokens.Error);
        tokens.IdentityToken.Should().NotBeNull();

        return tokens;
    }
}
