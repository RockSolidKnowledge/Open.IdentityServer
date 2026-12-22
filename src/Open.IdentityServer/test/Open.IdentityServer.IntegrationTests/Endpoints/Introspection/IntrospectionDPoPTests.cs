// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using AwesomeAssertions;
using IdentityServer.IntegrationTests.Common;
using IdentityServer.IntegrationTests.Utility;
using Microsoft.IdentityModel.Tokens;
using Open.IdentityServer.Models;
using Open.IdentityServer.Test.Utilities;
using Xunit;

namespace Open.IdentityServer.IntegrationTests.Endpoints.Introspection;

public class IntrospectionDPoPTests(ITestOutputHelper testOutputHelper) : DPoPTests(testOutputHelper)
{
    [Theory]
    [InlineData(AccessTokenType.Jwt, false)] //Optional Client
    [InlineData(AccessTokenType.Reference, true)] //Reference Token Client
    public async Task Introspect_WhenDPoPTokenUsed_ShouldContainCnfInResponse(AccessTokenType tokenType, bool dpopRequired)
    {
        ConfigureClient(grantTypes: GrantTypes.ClientCredentials, accessTokenType: tokenType, requireDPoP: dpopRequired, isPublic: false);

        SecurityKey key = DPoPProofGenerator.CreateDPoPKey();
        string keyThumb = DPoPProofGenerator.Thumprint(key);

        string accessToken = await GetAccessToken(key);
        TokenIntrospectionResponse introspectResponse = await PerformIntrospection(accessToken);

        introspectResponse.HttpStatusCode.Should().Be(HttpStatusCode.OK);
        
        Dictionary<string, object> values = introspectResponse.Json.Deserialize<Dictionary<string, object>>();
        values.Should().ContainKey("cnf");
        
        JsonElement cnfClaim = ((JsonElement)values["cnf"]);
        cnfClaim.ValueKind.Should().Be(JsonValueKind.Object);

        cnfClaim.GetPropertyCount().Should().Be(1);
        JsonElement jktClaim = cnfClaim.GetProperty("jkt");
        jktClaim.ValueKind.Should().Be(JsonValueKind.String);
        jktClaim.GetString().Should().BeEquivalentTo(keyThumb);
    }
    
    [Fact]
    public async Task Introspect_WhenBearerTokenUsed_ShouldNotContainCnfInResponse()
    {
        ConfigureClient(grantTypes: GrantTypes.ClientCredentials, accessTokenType: AccessTokenType.Reference, requireDPoP: false, isPublic: false);

        string accessToken = await GetAccessToken(key: null);
        TokenIntrospectionResponse introspectResponse = await PerformIntrospection(accessToken);

        introspectResponse.HttpStatusCode.Should().Be(HttpStatusCode.OK);
        
        Dictionary<string, object> values = introspectResponse.Json.Deserialize<Dictionary<string, object>>();
        values.Should().NotContainKey("cnf");
    }

    private async Task<string> GetAccessToken(SecurityKey key = null)
    {
        string proof = null;

        if (key != null)
        {
            proof = dPoPProofGenerator.CreateDPoPProof(IdentityServerPipeline.TokenEndpoint, HttpMethod.Post.Method,
                iat: fakeNow.AddSeconds(10), signingKey: key);
        }

        Dictionary<string, string> data = new Dictionary<string, string>
        {
            { "grant_type", "client_credentials" },
            { "client_id", DPoPClient.ClientId },
            { "client_secret", "secret" },
            { "scope", scope_name },
        };

        HttpResponseMessage response = await PerformTokenRequest(data, proof);

        response.IsSuccessStatusCode.Should().BeTrue();
        string json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        JsonElement result = JsonElement.Parse(json);

        string expectedTokenType = key == null
            ? OidcConstants.TokenResponse.BearerTokenType
            : OidcConstants.TokenResponse.DPoPTokenType;
        result.TryGetProperty("error", out _).Should().BeFalse();
        result.TryGetString("token_type").Should().Be(expectedTokenType);
        
        string accessToken = result.TryGetString("access_token");
        accessToken.Should().NotBeNullOrEmpty();
        return accessToken;
    }

    private async Task<TokenIntrospectionResponse> PerformIntrospection(string accessToken)
    {
        return await mockPipeline.BackChannelClient.IntrospectTokenAsync(new TokenIntrospectionRequest
        {
            Address = IdentityServerPipeline.IntrospectionEndpoint,
            ClientId = scope_name,
            ClientSecret = scope_secret,

            Token = accessToken ?? string.Empty
        }, TestContext.Current.CancellationToken);
    }
}