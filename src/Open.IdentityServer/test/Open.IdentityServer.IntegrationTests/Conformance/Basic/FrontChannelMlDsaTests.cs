// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net.Http;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using AwesomeAssertions;
using IdentityServer.IntegrationTests.Common;
using IdentityServer.IntegrationTests.Utility;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Open.IdentityServer;
using Open.IdentityServer.Configuration;
using Open.IdentityServer.Models;
using Open.IdentityServer.Services;
using Open.IdentityServer.Stores;
using Open.IdentityServer.Test;
using Open.IdentityServer.Validation;
using Xunit;

namespace IdentityServer.IntegrationTests.Conformance.Basic;

/// <summary>
/// An identity token from the authorize endpoint carries the hash claims OpenID Connect requires: at_hash for
/// id_token token and code id_token token, c_hash for code id_token and code id_token token, and s_hash for a state.
/// For ML-DSA they follow the OpenID Connect Token Hash Algorithm Implementer's Guide (draft 00): SHAKE256 with 64 bytes
/// of output, left-most half. At the token endpoint, where they are optional, ML-DSA identity tokens leave them out.
/// </summary>
public class FrontChannelMlDsaTests
{
    private const string Category = "Conformance.Basic.FrontChannelMlDsaTests";
    private const string NotSupported = "ML-DSA is not supported on this platform (needs OpenSSL 3.5+ or Windows CNG with PQC)";
    private const string HybridClient = "hybrid.client";
    private const string Rs256HybridClient = "rs256.hybrid.client";
    private const string ImplicitClient = "implicit.client";
    private const string ReferenceImplicitClient = "reference.implicit.client";
    private const string MlDsaImplicitClient = "ml_dsa.implicit.client";
    private const string RedirectUri = "https://client/callback";
    private const string ApiScope = "api";

    public enum Keys
    {
        MlDsaThenRsa,
        MlDsaOnly
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(Keys.MlDsaThenRsa, HybridClient, "code id_token")]
    [InlineData(Keys.MlDsaThenRsa, HybridClient, "code id_token token")]
    [InlineData(Keys.MlDsaThenRsa, ImplicitClient, "id_token token")]
    [InlineData(Keys.MlDsaThenRsa, MlDsaImplicitClient, "id_token token")]
    [InlineData(Keys.MlDsaOnly, HybridClient, "code id_token")]
    [InlineData(Keys.MlDsaOnly, HybridClient, "code id_token token")]
    [InlineData(Keys.MlDsaOnly, ImplicitClient, "id_token token")]
    [InlineData(Keys.MlDsaOnly, ReferenceImplicitClient, "id_token token")]
    public async Task Front_channel_id_token_signed_with_ml_dsa_should_carry_draft_hash_claims(Keys keys, string clientId, string responseType)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(keys);
        await pipeline.LoginAsync("bob");

        var response = await AuthorizeAsync(pipeline, clientId, responseType);

        response.IsError.Should().BeFalse(response.Error);
        var idToken = new JwtSecurityToken(response.IdentityToken);
        idToken.Header.Alg.Should().Be(SecurityAlgorithms.MlDsa65);
        ClaimValue(idToken, JwtClaimTypes.StateHash).Should().Be(DraftHash("state"));
        ClaimValue(idToken, JwtClaimTypes.AuthorizationCodeHash).Should().Be(response.Code == null ? null : DraftHash(response.Code));
        ClaimValue(idToken, JwtClaimTypes.AccessTokenHash).Should().Be(response.AccessToken == null ? null : DraftHash(response.AccessToken));
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(Keys.MlDsaThenRsa)]
    [InlineData(Keys.MlDsaOnly)]
    public async Task Id_token_alone_signed_with_ml_dsa_should_carry_only_s_hash(Keys keys)
    {
        // response_type=id_token binds no access token and no code; the request's state still gets s_hash.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(keys);
        await pipeline.LoginAsync("bob");

        var response = await AuthorizeAsync(pipeline, ImplicitClient, "id_token");

        response.IsError.Should().BeFalse(response.Error);
        var idToken = new JwtSecurityToken(response.IdentityToken);
        idToken.Header.Alg.Should().Be(SecurityAlgorithms.MlDsa65);
        ClaimValue(idToken, JwtClaimTypes.StateHash).Should().Be(DraftHash("state"));
        idToken.Claims.Select(c => c.Type).Should().NotContain([JwtClaimTypes.AccessTokenHash, JwtClaimTypes.AuthorizationCodeHash]);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Hybrid_id_token_from_token_endpoint_signed_with_ml_dsa_should_leave_out_optional_hash_claims()
    {
        // At the token endpoint at_hash is optional (OpenID Connect Core 3.1.3.6); for ML-DSA it is left out, as is s_hash,
        // so clients that cannot compute the draft hash yet keep working.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(Keys.MlDsaOnly);
        await pipeline.LoginAsync("bob");
        var authorization = await AuthorizeAsync(pipeline, HybridClient, "code id_token");
        
        var tokens = await RedeemCodeAsync(pipeline, HybridClient, authorization.Code!);

        var backChannel = new JwtSecurityToken(tokens.IdentityToken);
        backChannel.Header.Alg.Should().Be(SecurityAlgorithms.MlDsa65);
        backChannel.Claims.Select(c => c.Type).Should().NotContain([JwtClaimTypes.AccessTokenHash, JwtClaimTypes.StateHash]);
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(ImplicitClient, "token", ApiScope)]
    [InlineData(HybridClient, "code token", "openid")]
    public async Task Request_without_front_channel_id_token_should_succeed_when_ml_dsa_is_the_only_key(string clientId, string responseType, string scope)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(Keys.MlDsaOnly);
        await pipeline.LoginAsync("bob");

        var response = await AuthorizeAsync(pipeline, clientId, responseType, scope);

        response.IsError.Should().BeFalse(response.Error);
        response.AccessToken.Should().NotBeNullOrEmpty();
        response.IdentityToken.Should().BeNull();
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Hybrid_client_pinned_to_rs256_should_keep_sha256_hash_claims_when_ml_dsa_is_the_default()
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(Keys.MlDsaThenRsa);
        await pipeline.LoginAsync("bob");

        var authorization = await AuthorizeAsync(pipeline, Rs256HybridClient, "code id_token");
        authorization.IsError.Should().BeFalse(authorization.Error);
        var frontChannel = new JwtSecurityToken(authorization.IdentityToken);
        frontChannel.Header.Alg.Should().Be(SecurityAlgorithms.RsaSha256);
        ClaimValue(frontChannel, JwtClaimTypes.AuthorizationCodeHash)
            .Should().Be(CryptoHelper.CreateHashClaimValue(authorization.Code!, SecurityAlgorithms.RsaSha256));

        var tokens = await RedeemCodeAsync(pipeline, Rs256HybridClient, authorization.Code!);
        var backChannel = new JwtSecurityToken(tokens.IdentityToken);
        backChannel.Header.Alg.Should().Be(SecurityAlgorithms.RsaSha256);
        backChannel.Claims.Select(c => c.Type).Should().Contain([JwtClaimTypes.AccessTokenHash, JwtClaimTypes.StateHash]);
    }

    /// <summary>
    /// The draft's hash for ML-DSA, computed here independently of the server: SHAKE256 with 64 bytes of output,
    /// base64url of the left-most half.
    /// </summary>
    private static string DraftHash(string value) =>
        Base64UrlEncoder.Encode(Shake256.HashData(System.Text.Encoding.ASCII.GetBytes(value), 64)[..32]);

    private static string? ClaimValue(JwtSecurityToken token, string type) =>
        token.Claims.FirstOrDefault(c => c.Type == type)?.Value;

    private static async Task<TokenResponse> RedeemCodeAsync(IdentityServerPipeline pipeline, string clientId, string code)
    {
        var tokens = await new HttpClient(new MessageHandlerWrapper(pipeline.Handler!)).RequestAuthorizationCodeTokenAsync(new AuthorizationCodeTokenRequest
        {
            Address = IdentityServerPipeline.TokenEndpoint,
            ClientId = clientId,
            ClientSecret = "secret",
            Code = code,
            RedirectUri = RedirectUri
        }, TestContext.Current.CancellationToken);
        tokens.IsError.Should().BeFalse(tokens.Error);

        return tokens;
    }

    private static async Task<AuthorizeResponse> AuthorizeAsync(
        IdentityServerPipeline pipeline, string clientId, string responseType, string scope = "openid")
    {
        pipeline.BrowserClient!.AllowAutoRedirect = false;
        var url = pipeline.CreateAuthorizeUrl(clientId, responseType, scope, RedirectUri, state: "state", nonce: "nonce");
        var result = await pipeline.BrowserClient.GetAsync(url, TestContext.Current.CancellationToken);

        var location = result.Headers.Location?.ToString();
        location.Should().StartWith(RedirectUri, "the authorize endpoint should answer the client");
        return pipeline.ParseAuthorizationResponseUrl(location!);
    }

    private static IdentityServerPipeline CreatePipeline(Keys keys)
    {
        var pipeline = new IdentityServerPipeline();
        pipeline.IdentityScopes.Add(new IdentityResources.OpenId());
        pipeline.ApiScopes.Add(new ApiScope(ApiScope));
        pipeline.Clients.Add(Hybrid(HybridClient));
        pipeline.Clients.Add(HybridWithRs256(Rs256HybridClient));
        pipeline.Clients.Add(Implicit(ImplicitClient));
        var referenceImplicit = Implicit(ReferenceImplicitClient);
        referenceImplicit.AccessTokenType = AccessTokenType.Reference;
        pipeline.Clients.Add(referenceImplicit);
        var mlDsaImplicit = Implicit(MlDsaImplicitClient);
        mlDsaImplicit.AllowedIdentityTokenSigningAlgorithms.Add(SecurityAlgorithms.MlDsa65);
        pipeline.Clients.Add(mlDsaImplicit);
        pipeline.Users.Add(new TestUser
        {
            SubjectId = "bob",
            Username = "bob",
            Claims = [new Claim("name", "Bob Loblaw")]
        });
        pipeline.OnPostConfigureServices += services =>
        {
            // Replace the pipeline's developer RSA key, so that ML-DSA is registered first and becomes the default.
            var mlDsaKey = new MlDsaSecurityKey(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65)) { KeyId = "ml-dsa-key" };
            services.RemoveAll<ISigningCredentialStore>();
            services.RemoveAll<IValidationKeysStore>();
            var builder = services.AddIdentityServerBuilder().AddSigningCredential(mlDsaKey, SecurityAlgorithms.MlDsa65);
            if (keys == Keys.MlDsaThenRsa)
            {
                builder.AddSigningCredential(CryptoHelper.CreateRsaSecurityKey(), SecurityAlgorithms.RsaSha256);
            }
        };
        pipeline.Initialize();

        return pipeline;
    }

    private static Client HybridWithRs256(string clientId)
    {
        var client = Hybrid(clientId);
        client.AllowedIdentityTokenSigningAlgorithms.Add(SecurityAlgorithms.RsaSha256);
        return client;
    }

    private static Client Hybrid(string clientId) => new()
    {
        ClientId = clientId,
        ClientSecrets = new List<Secret> { new("secret".Sha256()) },
        AllowedGrantTypes = GrantTypes.Hybrid,
        AllowAccessTokensViaBrowser = true,
        AllowedScopes = { "openid", ApiScope },
        RequireConsent = false,
        RequirePkce = false,
        RedirectUris = { RedirectUri }
    };

    private static Client Implicit(string clientId) => new()
    {
        ClientId = clientId,
        AllowedGrantTypes = GrantTypes.Implicit,
        AllowAccessTokensViaBrowser = true,
        AllowedScopes = { "openid", ApiScope },
        RequireConsent = false,
        RedirectUris = { RedirectUri }
    };
}
