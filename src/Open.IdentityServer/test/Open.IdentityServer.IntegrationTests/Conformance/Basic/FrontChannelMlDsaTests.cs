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
/// The response types id_token token, code id_token and code id_token token need at_hash or c_hash in the identity
/// token, and an ML-DSA identity token carries neither. Configuration validation rejects an implicit or hybrid client
/// that lists ML-DSA; these tests cover the client that lists no algorithm on a server whose default (first registered)
/// signing key is ML-DSA. Such a request is refused before anything is stored, response_type=id_token alone needs no
/// hash and is signed with ML-DSA, and deployments without ML-DSA keep the key selection they always had.
/// </summary>
public class FrontChannelMlDsaTests
{
    private const string Category = "Conformance.Basic.FrontChannelMlDsaTests";
    private const string NotSupported = "ML-DSA is not supported on this platform (needs OpenSSL 3.5+ or Windows CNG with PQC)";
    private const string HybridClient = "hybrid.client";
    private const string Rs256HybridClient = "rs256.hybrid.client";
    private const string ImplicitClient = "implicit.client";
    private const string ReferenceImplicitClient = "reference.implicit.client";
    private const string Es256ImplicitClient = "es256.implicit.client";
    private const string MlDsaImplicitClient = "ml_dsa.implicit.client";
    private const string RedirectUri = "https://client/callback";
    private const string ApiScope = "api";

    public enum Keys
    {
        MlDsaThenRsa,
        MlDsaOnly,
        RsaOnly
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(Keys.MlDsaThenRsa, HybridClient, "code id_token")]
    [InlineData(Keys.MlDsaThenRsa, HybridClient, "code id_token token")]
    [InlineData(Keys.MlDsaThenRsa, ImplicitClient, "id_token token")]
    [InlineData(Keys.MlDsaOnly, HybridClient, "code id_token")]
    [InlineData(Keys.MlDsaOnly, HybridClient, "code id_token token")]
    [InlineData(Keys.MlDsaOnly, ImplicitClient, "id_token token")]
    public async Task Front_channel_request_should_be_refused_when_ml_dsa_is_the_default(Keys keys, string clientId, string responseType)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(keys);
        await pipeline.LoginAsync("bob");

        var response = await AuthorizeAsync(pipeline, clientId, responseType);

        response.Should().BeNull("the identity token would be signed with ML-DSA, so the user gets the error page");
        pipeline.ErrorMessage!.Error.Should().Be(OidcConstants.AuthorizeErrors.ServerError);
        pipeline.ErrorMessage.ErrorDescription.Should().NotContain("ML-DSA",
            "the error page is shown to the end user; the configuration detail belongs in the log");
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(ImplicitClient, "token", ApiScope)]
    [InlineData(HybridClient, "code token", "openid")]
    public async Task Request_without_front_channel_id_token_should_succeed_when_ml_dsa_is_the_only_key(string clientId, string responseType, string scope)
    {
        // No identity token goes through the front channel, so there are no hash claims to miss.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(Keys.MlDsaOnly);
        await pipeline.LoginAsync("bob");

        var response = await AuthorizeAsync(pipeline, clientId, responseType, scope);

        response.Should().NotBeNull(pipeline.ErrorMessage?.ErrorDescription);
        response!.IsError.Should().BeFalse(response.Error);
        response.AccessToken.Should().NotBeNullOrEmpty();
        response.IdentityToken.Should().BeNull();
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(HybridClient, "code id_token", "authorization_code")]
    [InlineData(ReferenceImplicitClient, "id_token token", "reference_token")]
    public async Task Refused_front_channel_request_should_not_store_grants(string clientId, string responseType, string grantType)
    {
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(Keys.MlDsaOnly);
        await pipeline.LoginAsync("bob");

        await AuthorizeAsync(pipeline, clientId, responseType);

        var grants = await pipeline.Server!.Services.GetRequiredService<IPersistedGrantStore>()
            .GetAllAsync(new PersistedGrantFilter { SubjectId = "bob" });
        grants.Should().NotContain(g => g.Type == grantType, "a refused request must not leave a code or token behind");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Refused_pushed_authorization_request_should_not_be_reusable()
    {
        // Every other error path of the authorize endpoint consumes the pushed request; this one must too.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(Keys.MlDsaOnly);
        await pipeline.LoginAsync("bob");
        var requestUri = await PushAsync(pipeline, HybridClient, "code id_token");

        await AuthorizePushedAsync(pipeline, HybridClient, requestUri);
        pipeline.ErrorMessage!.Error.Should().Be(OidcConstants.AuthorizeErrors.ServerError);

        pipeline.ErrorMessage = null;
        await AuthorizePushedAsync(pipeline, HybridClient, requestUri);
        pipeline.ErrorMessage!.Error.Should().Be(OidcConstants.AuthorizeErrors.InvalidRequest,
            "the pushed request was used up by the first, refused attempt");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Hybrid_client_pinned_to_rs256_should_keep_all_hash_claims_when_ml_dsa_is_the_default()
    {
        // The documented way to keep a hybrid client working once ML-DSA is the default key.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(Keys.MlDsaThenRsa);
        await pipeline.LoginAsync("bob");

        var authorization = await AuthorizeAsync(pipeline, Rs256HybridClient, "code id_token");
        authorization.Should().NotBeNull();
        authorization!.IsError.Should().BeFalse(authorization.Error);
        var frontChannel = new JwtSecurityToken(authorization.IdentityToken);
        frontChannel.Header.Alg.Should().Be(SecurityAlgorithms.RsaSha256);
        frontChannel.Claims.Select(c => c.Type).Should().Contain([JwtClaimTypes.AuthorizationCodeHash, JwtClaimTypes.StateHash]);

        var tokens = await new HttpClient(new MessageHandlerWrapper(pipeline.Handler!)).RequestAuthorizationCodeTokenAsync(new AuthorizationCodeTokenRequest
        {
            Address = IdentityServerPipeline.TokenEndpoint,
            ClientId = Rs256HybridClient,
            ClientSecret = "secret",
            Code = authorization.Code!,
            RedirectUri = RedirectUri
        }, TestContext.Current.CancellationToken);
        tokens.IsError.Should().BeFalse(tokens.Error);
        var backChannel = new JwtSecurityToken(tokens.IdentityToken);
        backChannel.Header.Alg.Should().Be(SecurityAlgorithms.RsaSha256);
        backChannel.Claims.Select(c => c.Type).Should().Contain([JwtClaimTypes.AccessTokenHash, JwtClaimTypes.StateHash]);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Server_without_ml_dsa_should_fail_as_before_when_no_key_matches_the_client()
    {
        // Needs no ML-DSA support. The client allows ES256 only and the server has only its RSA key.
        var pipeline = CreatePipeline(Keys.RsaOnly);
        await pipeline.LoginAsync("bob");

        var act = () => AuthorizeAsync(pipeline, Es256ImplicitClient, "id_token token");

        (await act.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage("No signing credential for algorithms (ES256) registered.");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Server_without_ml_dsa_should_select_front_channel_keys_from_the_client_list()
    {
        // Needs no ML-DSA support. A deployment that never configured ML-DSA asks the key material service only
        // for the client's own algorithm list, never for every credential.
        var calls = new KeyServiceCalls();
        var pipeline = CreatePipeline(Keys.RsaOnly, calls);
        await pipeline.LoginAsync("bob");

        var response = await AuthorizeAsync(pipeline, ImplicitClient, "id_token token");

        response.Should().NotBeNull();
        response!.IsError.Should().BeFalse(response.Error);
        calls.AllCredentials.Should().Be(0);
        calls.AllowedAlgorithms.Should().NotBeEmpty().And.OnlyContain(algorithms => algorithms.Count == 0);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Implicit_client_listing_ml_dsa_should_be_unknown_at_the_authorize_endpoint()
    {
        // Needs no ML-DSA support: the client store rejects the configuration before any key is chosen.
        var pipeline = CreatePipeline(Keys.RsaOnly);
        await pipeline.LoginAsync("bob");

        var response = await AuthorizeAsync(pipeline, MlDsaImplicitClient, "id_token");

        response.Should().BeNull("an invalid client has no trusted redirect URI, so the user gets the error page");
        pipeline.ErrorMessage!.Error.Should().Be(OidcConstants.AuthorizeErrors.UnauthorizedClient);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Front_channel_request_should_be_refused_when_client_lists_ml_dsa_and_configuration_validation_is_off()
    {
        // A host can bypass client validation (a custom validator, or a client store registered without AddClientStore).
        // The refusal still applies to a client that lists ML-DSA itself, so the user gets the error page, not a 500.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(Keys.MlDsaThenRsa,
            configureServices: services => services.AddTransient<IClientConfigurationValidator, NopClientConfigurationValidator>());
        await pipeline.LoginAsync("bob");

        var response = await AuthorizeAsync(pipeline, MlDsaImplicitClient, "id_token token");

        response.Should().BeNull("the identity token would be signed with ML-DSA, so the user gets the error page");
        pipeline.ErrorMessage!.Error.Should().Be(OidcConstants.AuthorizeErrors.ServerError);
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(Keys.MlDsaThenRsa)]
    [InlineData(Keys.MlDsaOnly)]
    public async Task Id_token_alone_should_be_signed_with_ml_dsa_when_ml_dsa_is_the_default(Keys keys)
    {
        // response_type=id_token needs neither at_hash nor c_hash. The request carries a state, so s_hash is left out too.
        Assert.SkipUnless(MLDsa.IsSupported, NotSupported);
        var pipeline = CreatePipeline(keys);
        await pipeline.LoginAsync("bob");

        var response = await AuthorizeAsync(pipeline, ImplicitClient, "id_token");

        response.Should().NotBeNull();
        response!.IsError.Should().BeFalse(response.Error);
        var idToken = new JwtSecurityToken(response.IdentityToken);
        idToken.Header.Alg.Should().Be(SecurityAlgorithms.MlDsa65);
        idToken.Claims.Select(c => c.Type).Should().NotContain(
            [JwtClaimTypes.AccessTokenHash, JwtClaimTypes.AuthorizationCodeHash, JwtClaimTypes.StateHash]);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Server_without_ml_dsa_should_not_look_up_a_key_for_a_client_pinned_to_another_algorithm()
    {
        // Needs no ML-DSA support. The client allows ES256 only and the server has only its RSA key, but the host's token
        // service signs elsewhere, so the request succeeded before ML-DSA support and must still succeed.
        var pipeline = CreatePipeline(Keys.RsaOnly,
            configureServices: services => services.AddTransient<ITokenService, ExternalSigningTokenService>());
        await pipeline.LoginAsync("bob");

        var response = await AuthorizeAsync(pipeline, Es256ImplicitClient, "id_token token", state: null);

        response.Should().NotBeNull();
        response!.IsError.Should().BeFalse(response.Error);
        response.AccessToken.Should().Be("externally.signed.token");
    }

    /// <summary>
    /// Returns the response sent to the client, or null when the server sends the user to its error page instead,
    /// in which case the pipeline's ErrorMessage holds the error.
    /// </summary>
    private static async Task<AuthorizeResponse?> AuthorizeAsync(
        IdentityServerPipeline pipeline, string clientId, string responseType, string scope = "openid", string? state = "state")
    {
        var url = pipeline.CreateAuthorizeUrl(clientId, responseType, scope, RedirectUri, state: state, nonce: "nonce");
        return await FollowAuthorizeAsync(pipeline, url);
    }

    private static async Task AuthorizePushedAsync(IdentityServerPipeline pipeline, string clientId, string requestUri)
    {
        var response = await FollowAuthorizeAsync(pipeline, pipeline.CreateParUrl(clientId, requestUri)!);
        response.Should().BeNull("the request should end on the error page");
    }

    private static async Task<AuthorizeResponse?> FollowAuthorizeAsync(IdentityServerPipeline pipeline, string url)
    {
        pipeline.BrowserClient!.AllowAutoRedirect = false;
        var result = await pipeline.BrowserClient.GetAsync(url, TestContext.Current.CancellationToken);

        ((int)result.StatusCode).Should().BeInRange(300, 399, "the authorize endpoint should redirect, not fail");
        var location = result.Headers.Location!.ToString();
        if (location.StartsWith(RedirectUri))
        {
            return pipeline.ParseAuthorizationResponseUrl(location);
        }

        location.Should().StartWith(IdentityServerPipeline.ErrorPage, "a request that is not answered must end on the error page");
        await pipeline.BrowserClient.GetAsync(location, TestContext.Current.CancellationToken);
        return null;
    }

    private static async Task<string> PushAsync(IdentityServerPipeline pipeline, string clientId, string responseType)
    {
        var response = await pipeline.BackChannelClient!.PostAsync(
            IdentityServerPipeline.PushedAuthorizatioRequestEndpoint,
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["client_secret"] = "secret",
                ["response_type"] = responseType,
                ["scope"] = "openid",
                ["redirect_uri"] = RedirectUri,
                ["state"] = "state",
                ["nonce"] = "nonce"
            }),
            TestContext.Current.CancellationToken);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.IsSuccessStatusCode.Should().BeTrue(json);

        return JsonDocument.Parse(json).RootElement.GetProperty("request_uri").GetString()!;
    }

    private static IdentityServerPipeline CreatePipeline(Keys keys, KeyServiceCalls? calls = null, Action<IServiceCollection>? configureServices = null)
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
        var es256Implicit = Implicit(Es256ImplicitClient);
        es256Implicit.AllowedIdentityTokenSigningAlgorithms.Add(SecurityAlgorithms.EcdsaSha256);
        pipeline.Clients.Add(es256Implicit);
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
            if (keys != Keys.RsaOnly)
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
            }

            configureServices?.Invoke(services);

            if (calls != null)
            {
                services.AddTransient<DefaultKeyMaterialService>();
                services.AddTransient<IKeyMaterialService>(sp =>
                    new RecordingKeyMaterialService(sp.GetRequiredService<DefaultKeyMaterialService>(), calls));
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

    /// <summary>
    /// A token service that signs elsewhere, for example in an HSM, and never asks the key material service for a key.
    /// </summary>
    private class ExternalSigningTokenService : ITokenService
    {
        public Task<Token> CreateIdentityTokenAsync(TokenCreationRequest request) =>
            Task.FromResult(new Token(OidcConstants.TokenTypes.IdentityToken) { ClientId = request.ValidatedRequest.Client.ClientId, Lifetime = 300, Claims = new List<Claim>() });

        public Task<Token> CreateAccessTokenAsync(TokenCreationRequest request) =>
            Task.FromResult(new Token(OidcConstants.TokenTypes.AccessToken) { ClientId = request.ValidatedRequest.Client.ClientId, Lifetime = 300, Claims = new List<Claim>() });

        public Task<string> CreateSecurityTokenAsync(Token token) => Task.FromResult("externally.signed.token");
    }

    private class KeyServiceCalls
    {
        public int AllCredentials;
        public ConcurrentQueue<List<string>> AllowedAlgorithms { get; } = new();
    }

    private class RecordingKeyMaterialService(IKeyMaterialService inner, KeyServiceCalls calls) : IKeyMaterialService
    {
        public Task<IEnumerable<SecurityKeyInfo>> GetValidationKeysAsync() => inner.GetValidationKeysAsync();

        public Task<SigningCredentials> GetSigningCredentialsAsync(IEnumerable<string>? allowedAlgorithms = null)
        {
            calls.AllowedAlgorithms.Enqueue(allowedAlgorithms?.ToList() ?? []);
            return inner.GetSigningCredentialsAsync(allowedAlgorithms);
        }

        public Task<IEnumerable<SigningCredentials>> GetAllSigningCredentialsAsync()
        {
            System.Threading.Interlocked.Increment(ref calls.AllCredentials);
            return inner.GetAllSigningCredentialsAsync();
        }
    }
}
