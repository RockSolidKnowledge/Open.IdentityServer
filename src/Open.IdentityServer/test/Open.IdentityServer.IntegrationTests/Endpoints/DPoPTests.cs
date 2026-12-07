// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using IdentityServer.IntegrationTests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Open.IdentityServer.Models;
using Open.IdentityServer.Storage.Models;
using Open.IdentityServer.Stores;
using Open.IdentityServer.Test;
using Open.IdentityServer.Test.Utilities;
using Xunit;

namespace Open.IdentityServer.IntegrationTests.Endpoints;

//All DPoP integration tests need to run as part of the same collection, as the tests are built by modifying a single
//client registration and should be run sequentially.
[Collection("DPoP Integration Tests")]
public abstract class DPoPTests
{
    protected readonly ITestOutputHelper testOutputHelper;
    protected readonly IdentityServerPipeline mockPipeline = new();
    protected readonly TimeProvider fakeTimeProvider = TimeProvider.System;

    protected IAuthorizationCodeStore authorizationCodeStore;
    protected IRefreshTokenStore refreshTokenStore;
    protected IReferenceTokenStore referenceTokenStore;

    protected readonly DPoPProofGenerator dPoPProofGenerator;

    // protected readonly DateTimeOffset fakeNow = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    protected DateTimeOffset fakeNow => fakeTimeProvider.GetUtcNow();

    protected string client_id = "client";
    protected string client_secret = "secret";

    protected string scope_name = "api";
    protected string scope_secret = "api_secret";
    
    protected static Client DPoPClient = new Client
    {
        ClientName = "Code Client",
        Enabled = true,
        ClientId = "dpop-client",

        AllowedGrantTypes = GrantTypes.Code,
        AllowedScopes =
        [
            "openid", "profile", "api"
        ],

        RequireConsent = false,
        RequirePkce = false,
        RequireClientSecret = false,
        RedirectUris = (List<string>)[
            "https://server/cb",
            "oob://implicit/cb",
        ],

        AuthorizationCodeLifetime = 60,
        AllowOfflineAccess = true,
    };

    protected DPoPTests(ITestOutputHelper testOutputHelper)
    {
        this.testOutputHelper = testOutputHelper;
        
        dPoPProofGenerator = new DPoPProofGenerator(fakeTimeProvider);
        
        mockPipeline.Clients.Add(DPoPClient);

        mockPipeline.Users.Add(new TestUser
        {
            SubjectId = "bob",
            Username = "bob",
            Password = "password",
            Claims =
            [
                new Claim("name", "Bob Loblaw"),
                new Claim("email", "bob@loblaw.com"),
                new Claim("role", "Attorney")
            ]
        });

        mockPipeline.IdentityScopes.AddRange([new IdentityResources.OpenId()]);

        mockPipeline.ApiResources.AddRange([
            new ApiResource
            {
                Name = "api",
                ApiSecrets = new List<Secret> { new Secret(scope_secret.Sha256()) },
                Scopes = {scope_name}
            }
        ]);

        mockPipeline.ApiScopes.AddRange([
            new ApiScope
            {
                Name = scope_name
            }
        ]);

        mockPipeline.OnPreConfigure += app =>
        {
            authorizationCodeStore = app.ApplicationServices.GetRequiredService<IAuthorizationCodeStore>();
            refreshTokenStore = app.ApplicationServices.GetRequiredService<IRefreshTokenStore>();
            referenceTokenStore = app.ApplicationServices.GetRequiredService<IReferenceTokenStore>();
        };

        mockPipeline.Initialize();
    }

    protected void ConfigureClient(
        ICollection<string> grantTypes = null, 
        AccessTokenType accessTokenType = AccessTokenType.Jwt, 
        bool requireDPoP = false, 
        DPoPTokenExpirationValidationMode validationMode = DPoPTokenExpirationValidationMode.Iat,
        bool allowTokensViaBrowser = false,
        bool isPublic = true,
        bool updateAccessTokenClaimsOnRefresh = false)
    {
        DPoPClient.AllowedGrantTypes = grantTypes ?? GrantTypes.Code;
        DPoPClient.AccessTokenType = accessTokenType;
        DPoPClient.RequireDPoP = requireDPoP;
        DPoPClient.DPoPValidationMode = validationMode;
        DPoPClient.AllowAccessTokensViaBrowser = allowTokensViaBrowser;
        DPoPClient.UpdateAccessTokenClaimsOnRefresh = updateAccessTokenClaimsOnRefresh;
        
        DPoPClient.RequireClientSecret = !isPublic;
        DPoPClient.ClientSecrets = (List<Secret>)[new Secret(client_secret.Sha256())];
    }
    
    protected async Task<HttpResponseMessage> PerformCodeFlowTokenRequest(string code, string dpopProof = null)
    {
        var data = new Dictionary<string, string>
        {
            { "grant_type", "authorization_code" },
            { "code", code },
            { "redirect_uri", "https://server/cb" },
        };

        return await PerformTokenRequest(data, dpopProof);
    }

    protected async Task<HttpResponseMessage> PerformRefreshTokenExchangeRequest(string refreshToken,
        string dpopProof = null)
    {
        var data = new Dictionary<string, string>
        {
            { "grant_type", "refresh_token" },
            { "refresh_token", refreshToken },
        };

        return await PerformTokenRequest(data, dpopProof);
    }

    protected async Task<HttpResponseMessage> PerformTokenRequest(Dictionary<string, string> data, string dpopProof = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, IdentityServerPipeline.TokenEndpoint);
        
        // Setup Client Info
        if (DPoPClient.RequireClientSecret)
        {
            string credentials =
                $"{WebUtility.UrlEncode(DPoPClient.ClientId)}:{WebUtility.UrlEncode(client_secret)}";
            string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials));
            request.Headers.Add("Authorization", $"Basic {encoded}");
        }
        else
        {
            data["client_id"] = DPoPClient.ClientId;
        }

        request.Content = new FormUrlEncodedContent(data);

        // Custom headers (e.g. a DPoP proof JWT)
        if (!string.IsNullOrEmpty(dpopProof))
        {
            request.Headers.Add("DPoP", dpopProof);
        }

        return await mockPipeline.BackChannelClient!.SendAsync(
            request,
            TestContext.Current.CancellationToken);
    }
}