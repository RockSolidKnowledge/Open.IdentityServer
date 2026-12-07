// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using AwesomeAssertions;
using IdentityServer.IntegrationTests.Common;
using IdentityServer.IntegrationTests.Utility;
using Microsoft.IdentityModel.Tokens;
using Open.IdentityServer.Storage.Models;
using Open.IdentityServer.Test.Utilities;
using Open.IdentityServer.Validation;
using Xunit;

namespace Open.IdentityServer.IntegrationTests.Endpoints.PushedAuthorization;

public class PushBasedAuthorizationDPoPRequestTests(ITestOutputHelper testOutputHelper) : DPoPTests(testOutputHelper)
{
    private const string Category = "PAR Endpoint - DPoP";
    
    private async Task<HttpResponseMessage> SendParRequest(IEnumerable<string> scopes, string boundJkt = null, string dpopProof = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, IdentityServerPipeline.PushedAuthorizatioRequestEndpoint);
        
        var parameters = new Dictionary<string, string>
        {
            [OidcConstants.AuthorizeRequest.ClientId] = DPoPClient.ClientId,
            [OidcConstants.TokenRequest.ClientSecret] = "secret",
            [OidcConstants.AuthorizeRequest.RedirectUri] = DPoPClient.RedirectUris.First(),
            [OidcConstants.AuthorizeRequest.ResponseType] = OidcConstants.ResponseTypes.Code,
            [OidcConstants.AuthorizeRequest.Scope] = String.Join(" ", scopes),
            [OidcConstants.AuthorizeRequest.State] = "1234567890",
        };
        
        // Add DPoP Proof Header When Provided
        if (!string.IsNullOrEmpty(dpopProof))
        {
            request.Headers.Add("DPoP", dpopProof);
        }

        // Add DPoP Proof Thumbprint When Provided
        if (!string.IsNullOrWhiteSpace(boundJkt))
        {
            parameters[OidcConstants.AuthorizeRequest.DPoPKeyThumbprint] = boundJkt;
        }

        request.Content = new FormUrlEncodedContent(parameters); 
        
        return await mockPipeline.BackChannelClient!.SendAsync(
            request,
            TestContext.Current.CancellationToken);
    }
    
    private async Task<string> GetAuthorizationCodeAsync(string clientId, string requestUri)
    {
        await mockPipeline.LoginAsync("bob");
        mockPipeline.BrowserClient!.AllowAutoRedirect = false;

        var url = mockPipeline.CreateParUrl(clientId, requestUri);

        var response = await mockPipeline.BrowserClient!.GetAsync(url, TestContext.Current.CancellationToken);
        var authorization = new AuthorizeResponse(response.Headers.Location!.ToString());
        return authorization.Code!;
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task PAR_WhenDPoPProofHeaderPresent_ShouldAuthCodeRequestShouldBindAuthCodeRequest()
    {
        ConfigureClient();

        var key = DPoPProofGenerator.CreateDPoPKey();
        var keyThumb = DPoPProofGenerator.Thumprint(key);
        
        var parProof = dPoPProofGenerator.CreateDPoPProof(IdentityServerPipeline.PushedAuthorizatioRequestEndpoint, HttpMethod.Post.Method,
            iat: fakeNow.AddSeconds(50), signingKey: key);
        
        var parResponse = await SendParRequest(["openid", "api"], dpopProof: parProof);
        string parUri = await IsValidParResponse(parResponse);

        var code = await GetAuthorizationCodeAsync(DPoPClient.ClientId, parUri);

        await AssertRedeemCodeWithMismatchedProofFails(code);
        
        var tokenProof = dPoPProofGenerator.CreateDPoPProof(IdentityServerPipeline.TokenEndpoint, HttpMethod.Post.Method,
            iat: fakeNow.AddSeconds(50), signingKey: key);

        await AssertRedeemCodeWithCorrectProofSucceeds(code, tokenProof, keyThumb);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task PAR_WhenDPoPProofHeaderPresent_SignedWithUnsupportedAlgorithm_ShouldReturnInvalidDPoPProofError()
    {
        ConfigureClient();
        mockPipeline.Options!.DPoP.SupportedDPoPSigningAlgorithms = [SecurityAlgorithms.RsaSha512];

        var key = DPoPProofGenerator.CreateDPoPKey(SecurityAlgorithms.RsaSha256);
        var keyThumb = DPoPProofGenerator.Thumprint(key);
        
        var parProof = dPoPProofGenerator.CreateDPoPProof(IdentityServerPipeline.PushedAuthorizatioRequestEndpoint, HttpMethod.Post.Method,
            iat: fakeNow.AddSeconds(50), signingKey: key, signingAlg: SecurityAlgorithms.RsaSha256);
        
        var parResponse = await SendParRequest(["openid", "api"], dpopProof: parProof);
        await IsBadResponse(parResponse, ValidationConstants.DPoPErrorDescriptions.UnsupportedDPoPSigningAlgorithm);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task PAR_WhenDPoPProofJktPresent_ShouldAuthCodeRequestShouldBindAuthCodeRequest()
    {
        ConfigureClient();

        var key = DPoPProofGenerator.CreateDPoPKey();
        var keyThumb = DPoPProofGenerator.Thumprint(key);
        
        HttpResponseMessage parResponse = await SendParRequest(["openid", "api"], boundJkt: keyThumb);
        string parUri = await IsValidParResponse(parResponse);

        var code = await GetAuthorizationCodeAsync(DPoPClient.ClientId, parUri);

        await AssertRedeemCodeWithMismatchedProofFails(code);
        
        var tokenProof = dPoPProofGenerator.CreateDPoPProof(IdentityServerPipeline.TokenEndpoint, HttpMethod.Post.Method,
            iat: fakeNow.AddSeconds(50), signingKey: key);

        await AssertRedeemCodeWithCorrectProofSucceeds(code, tokenProof, keyThumb);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task PAR_WhenDPoPProofHeaderAndJktMatch_ShouldPass()
    {
        ConfigureClient();

        var key = DPoPProofGenerator.CreateDPoPKey();
        var keyThumb = DPoPProofGenerator.Thumprint(key);
        
        var parProof = dPoPProofGenerator.CreateDPoPProof(IdentityServerPipeline.PushedAuthorizatioRequestEndpoint, HttpMethod.Post.Method,
            iat: fakeNow.AddSeconds(50), signingKey: key);
        
        HttpResponseMessage parResponse = await SendParRequest(["openid", "api"], dpopProof: parProof, boundJkt: keyThumb);
        
        await IsValidParResponse(parResponse);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task PAR_WhenClientRequiresDPoP_AndNoProofProvided_ShouldPass()
    {
        ConfigureClient(requireDPoP: true);
        
        HttpResponseMessage parResponse = await SendParRequest(["openid", "api"]);
        
        await IsValidParResponse(parResponse);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task PAR_WhenDPoPProofHeaderAndJktDontMatch_ShouldFail()
    {
        ConfigureClient();

        var key = DPoPProofGenerator.CreateDPoPKey();

        var otherKey = DPoPProofGenerator.CreateDPoPKey();
        var otherKeyThumb = DPoPProofGenerator.Thumprint(otherKey);
        
        var parProof = dPoPProofGenerator.CreateDPoPProof(IdentityServerPipeline.PushedAuthorizatioRequestEndpoint, HttpMethod.Post.Method,
            iat: fakeNow.AddSeconds(50), signingKey: key);
        
        HttpResponseMessage parResponse = await SendParRequest(["openid", "api"], dpopProof: parProof, boundJkt: otherKeyThumb);

        await IsBadResponse(parResponse);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task PAR_WhenDPoPProofHtuTokenEndpoint_ShouldFail()
    {
        ConfigureClient();

        var key = DPoPProofGenerator.CreateDPoPKey();
        var keyThumb = DPoPProofGenerator.Thumprint(key);
        
        var parProof = dPoPProofGenerator.CreateDPoPProof(IdentityServerPipeline.TokenEndpoint, HttpMethod.Post.Method,
            iat: fakeNow.AddSeconds(50), signingKey: key);
        
        HttpResponseMessage parResponse = await SendParRequest(["openid", "api"], dpopProof: parProof);

        await IsBadResponse(parResponse);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task PAR_WhenDPoPProofTamperedWith_ShouldFail()
    {
        ConfigureClient();

        var key = DPoPProofGenerator.CreateDPoPKey();
        
        var otherKey = DPoPProofGenerator.CreateDPoPKey();
        
        var parProof = dPoPProofGenerator.CreateDPoPProof(IdentityServerPipeline.PushedAuthorizatioRequestEndpoint, HttpMethod.Post.Method,
            iat: fakeNow.AddSeconds(50), signingKey: key, headerKey: otherKey);
        
        HttpResponseMessage parResponse = await SendParRequest(["openid", "api"], dpopProof: parProof);

        await IsBadResponse(parResponse);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task PAR_WhenClientRequiresNonce_ShouldFailWithNonce_ThenSucceedWhenNonceUsed()
    {
        ConfigureClient(validationMode: DPoPTokenExpirationValidationMode.Nonce);

        var key = DPoPProofGenerator.CreateDPoPKey();

        var firstProof = dPoPProofGenerator.CreateDPoPProof(IdentityServerPipeline.PushedAuthorizatioRequestEndpoint,
            HttpMethod.Post.Method,
            iat: fakeNow.AddSeconds(50), signingKey: key);
        
        HttpResponseMessage firstParResponse = await SendParRequest(["openid", "api"], dpopProof: firstProof);
        var nonce = await IsUseNonceResponse(firstParResponse);
        
        var secondProof = dPoPProofGenerator.CreateDPoPProof(IdentityServerPipeline.PushedAuthorizatioRequestEndpoint,
            HttpMethod.Post.Method,
            iat: fakeNow.AddSeconds(50), signingKey: key, nonce: nonce);
        
        HttpResponseMessage secondParResponse = await SendParRequest(["openid", "api"], dpopProof: secondProof);
        
        await IsValidParResponse(secondParResponse);
    }

    private async Task AssertRedeemCodeWithMismatchedProofFails(string code)
    {
        var otherKey = DPoPProofGenerator.CreateDPoPKey();
        
        var otherProof = dPoPProofGenerator.CreateDPoPProof(IdentityServerPipeline.TokenEndpoint, HttpMethod.Post.Method,
            iat: fakeNow.AddSeconds(50), signingKey: otherKey);
        
        var response = await PerformCodeFlowTokenRequest(code, otherProof);
        response.IsSuccessStatusCode.Should().BeFalse();
        
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonElement.Parse(json);
        result.TryGetProperty("error", out _).Should().BeTrue();
        result.TryGetString("error").Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
    }

    private async Task AssertRedeemCodeWithCorrectProofSucceeds(string code, string proof, string proofThumb)
    {
        var response = await PerformCodeFlowTokenRequest(code, proof);

        response.IsSuccessStatusCode.Should().BeTrue();
        
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonElement.Parse(json);
        result.TryGetProperty("error", out _).Should().BeFalse();
        result.TryGetString("token_type").Should().Be("DPoP");
        result.TryGetString("access_token").Should().NotBeNullOrEmpty()
            .And.BeAccessToken()
            .WithClaim("cnf", $"{{\"jkt\":\"{proofThumb}\"}}");
    }

    private async Task<string> IsValidParResponse(HttpResponseMessage parResponse)
    {
        parResponse.IsSuccessStatusCode.Should().BeTrue();
        var json = await parResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonElement.Parse(json);
        
        result.TryGetProperty("request_uri", out JsonElement uriJsonElement).Should().BeTrue();
        string parUri = uriJsonElement.GetString();
        parUri.Should().NotBeNull();

        return parUri;
    }

    private async Task IsBadResponse(HttpResponseMessage parResponse, string descriptionContains = null)
    {
        parResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        
        var json = await parResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonElement.Parse(json);
        result.TryGetProperty("error", out _).Should().BeTrue();
        result.TryGetString("error").Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);

        if (!string.IsNullOrWhiteSpace(descriptionContains))
        {
            result.TryGetString("error_description").Should().Contain(descriptionContains);
        }
    }

    private async Task<string> IsUseNonceResponse(HttpResponseMessage parResponse)
    {
        parResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        
        var json = await parResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonElement.Parse(json);
        result.TryGetProperty("error", out _).Should().BeTrue();
        result.TryGetString("error").Should().Be(OidcConstants.TokenErrors.UseDPoPNonce);
        
        var nonce = parResponse.Headers.GetValues(OidcConstants.HttpHeaders.DPoPNonce).SingleOrDefault();
        nonce.Should().NotBeNullOrWhiteSpace();
        return nonce;
    }
}