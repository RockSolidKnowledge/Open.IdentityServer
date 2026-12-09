// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Collections.Generic;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Open.IdentityServer.Configuration;
using Open.IdentityServer.Models;
using Open.IdentityServer.Services;
using Open.IdentityServer.Validation;
using Xunit;

namespace Open.IdentityServer.UnitTests.Validation;

/// <summary>
/// ML-DSA id tokens carry no at_hash, c_hash or s_hash until a specification defines a hash for ML-DSA,
/// so a client that may request a response type needing those claims must not be allowed ML-DSA id tokens:
/// a hybrid client (code id_token), or an implicit client that receives access tokens via the browser (id_token token).
/// These tests need no ML-DSA support from the platform: they only look at configuration.
/// </summary>
public class ClientConfigurationValidationMlDsa
{
    private const string Category = "Client Configuration Validation Tests";

    private readonly IClientConfigurationValidator _validator =
        new DefaultClientConfigurationValidator(new IdentityServerOptions(), new Mock<ITelemetryService>().Object);

    [Theory]
    [Trait("Category", Category)]
    [InlineData(GrantType.Implicit, "ML-DSA-44")]
    [InlineData(GrantType.Implicit, "ML-DSA-65")]
    [InlineData(GrantType.Implicit, "ML-DSA-87")]
    [InlineData(GrantType.Hybrid, "ML-DSA-44")]
    [InlineData(GrantType.Hybrid, "ML-DSA-65")]
    [InlineData(GrantType.Hybrid, "ML-DSA-87")]
    public async Task Front_channel_id_token_client_allowed_ml_dsa_should_fail(string grantType, string algorithm)
    {
        var client = FrontChannelClient([grantType], algorithm);

        var context = await ValidateAsync(client);

        context.IsValid.Should().BeFalse();
        context.ErrorMessage.Should().Contain(algorithm);
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(GrantType.Implicit)]
    [InlineData(GrantType.Hybrid)]
    public async Task Front_channel_id_token_client_combined_with_client_credentials_and_allowed_ml_dsa_should_fail(string grantType)
    {
        var client = FrontChannelClient([grantType, GrantType.ClientCredentials], "ML-DSA-65");

        var context = await ValidateAsync(client);

        context.IsValid.Should().BeFalse();
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(GrantType.Implicit)]
    [InlineData(GrantType.Hybrid)]
    public async Task Front_channel_id_token_client_allowed_rsa_and_ml_dsa_should_fail(string grantType)
    {
        // Which allowed algorithm signs depends on the order the keys were registered, so a client that lists
        // ML-DSA at all can get an ML-DSA identity token.
        var client = FrontChannelClient([grantType], SecurityAlgorithms.RsaSha256, "ML-DSA-65");

        var context = await ValidateAsync(client);

        context.IsValid.Should().BeFalse();
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData(GrantType.Implicit)]
    [InlineData(GrantType.Hybrid)]
    public async Task Front_channel_id_token_client_allowed_only_classical_algorithms_should_succeed(string grantType)
    {
        var client = FrontChannelClient([grantType], SecurityAlgorithms.RsaSha256, SecurityAlgorithms.EcdsaSha256);

        var context = await ValidateAsync(client);

        context.IsValid.Should().BeTrue(context.ErrorMessage);
    }

    [Theory]
    [Trait("Category", Category)]
    [InlineData("ML-DSA-44")]
    [InlineData("ML-DSA-65")]
    [InlineData("ML-DSA-87")]
    public async Task Code_flow_client_allowed_ml_dsa_should_succeed(string algorithm)
    {
        var client = FrontChannelClient([GrantType.AuthorizationCode], algorithm);

        var context = await ValidateAsync(client);

        context.IsValid.Should().BeTrue(context.ErrorMessage);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Implicit_client_without_access_tokens_via_browser_allowed_ml_dsa_should_succeed()
    {
        // Such a client can only request response_type=id_token, which needs no hash claim.
        var client = FrontChannelClient([GrantType.Implicit], "ML-DSA-65");
        client.AllowAccessTokensViaBrowser = false;

        var context = await ValidateAsync(client);

        context.IsValid.Should().BeTrue(context.ErrorMessage);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Hybrid_client_without_access_tokens_via_browser_allowed_ml_dsa_should_fail()
    {
        // code id_token needs c_hash whether or not the client may receive access tokens via the browser.
        var client = FrontChannelClient([GrantType.Hybrid], "ML-DSA-65");
        client.AllowAccessTokensViaBrowser = false;

        var context = await ValidateAsync(client);

        context.IsValid.Should().BeFalse();
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Client_credentials_client_allowed_ml_dsa_should_succeed()
    {
        var client = new Client
        {
            ClientId = "id",
            AllowedGrantTypes = GrantTypes.ClientCredentials,
            ClientSecrets = { new Secret("secret".Sha256()) },
            AllowedScopes = { "api" },
            AllowedIdentityTokenSigningAlgorithms = { "ML-DSA-65" }
        };

        var context = await ValidateAsync(client);

        context.IsValid.Should().BeTrue(context.ErrorMessage);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Front_channel_client_allowed_ml_dsa_should_fail_when_host_overrides_grant_type_validation()
    {
        // Hosts commonly override ValidateGrantTypesAsync for their own grant rules; that must not drop the ML-DSA rule.
        IClientConfigurationValidator validator =
            new CustomGrantTypeRulesValidator(new IdentityServerOptions(), new Mock<ITelemetryService>().Object);
        var context = new ClientConfigurationValidationContext(FrontChannelClient([GrantType.Implicit], "ML-DSA-65"));

        await validator.ValidateAsync(context);

        context.IsValid.Should().BeFalse();
        context.ErrorMessage.Should().Contain("ML-DSA-65");
    }

    private class CustomGrantTypeRulesValidator(IdentityServerOptions options, ITelemetryService telemetry)
        : DefaultClientConfigurationValidator(options, telemetry)
    {
        protected override Task ValidateGrantTypesAsync(ClientConfigurationValidationContext context) => Task.CompletedTask;
    }

    private static Client FrontChannelClient(ICollection<string> grantTypes, params string[] identityTokenAlgorithms)
    {
        var client = new Client
        {
            ClientId = "id",
            AllowedGrantTypes = grantTypes,
            AllowAccessTokensViaBrowser = true,
            RequireClientSecret = false,
            RedirectUris = { "https://client/callback" },
            AllowedScopes = { "openid" }
        };

        foreach (var algorithm in identityTokenAlgorithms)
        {
            client.AllowedIdentityTokenSigningAlgorithms.Add(algorithm);
        }

        return client;
    }

    private async Task<ClientConfigurationValidationContext> ValidateAsync(Client client)
    {
        var context = new ClientConfigurationValidationContext(client);
        await _validator.ValidateAsync(context);

        return context;
    }
}
