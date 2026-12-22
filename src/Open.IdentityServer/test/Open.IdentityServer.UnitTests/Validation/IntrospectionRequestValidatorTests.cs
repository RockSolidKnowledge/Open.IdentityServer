// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Modified by Rock Solid Knowledge Ltd. Copyright in modifications 2026, Rock Solid Knowledge Ltd.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.


using System;
using System.Collections.Specialized;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Open.IdentityServer.UnitTests.Common;
using Open.IdentityServer.UnitTests.Validation.Setup;
using Open.IdentityServer.Models;
using Open.IdentityServer.Stores;
using Open.IdentityServer.Validation;
using Xunit;

namespace Open.IdentityServer.UnitTests.Validation;

public class IntrospectionRequestValidatorTests
{
    private const string Category = "Introspection request validation";

    private IntrospectionRequestValidator _subject;
    private IReferenceTokenStore _referenceTokenStore;

    public IntrospectionRequestValidatorTests()
    {
        _referenceTokenStore = Factory.CreateReferenceTokenStore();
        var tokenValidator = Factory.CreateTokenValidator(_referenceTokenStore);

        _subject = new IntrospectionRequestValidator(tokenValidator, TestLogger.Create<IntrospectionRequestValidator>());
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task valid_token_should_successfully_validate()
    {
        var token = new Token {
            CreationTime = DateTime.UtcNow,
            Issuer = "http://op",
            ClientId = "codeclient",
            Lifetime = 1000,
            Claims =
            {
                new System.Security.Claims.Claim("scope", "a"),
                new System.Security.Claims.Claim("scope", "b")
            }
        };
        var handle = await _referenceTokenStore.StoreReferenceTokenAsync(token);
            
        var param = new NameValueCollection()
        {
            { "token", handle}
        };

        var result = await _subject.ValidateAsync(param, null);

        result.IsError.Should().Be(false);
        result.IsActive.Should().Be(true);
        result.Claims.Count().Should().Be(6);
        result.Token.Should().Be(handle);

        var claimTypes = result.Claims.Select(x => x.Type).ToArray();
        claimTypes.Should().Contain(JwtClaimTypes.IssuedAt);
        claimTypes.Should().Contain(JwtClaimTypes.Issuer);
        claimTypes.Should().Contain(JwtClaimTypes.NotBefore);
        claimTypes.Should().Contain(JwtClaimTypes.Expiration);
        claimTypes.Should().Contain(JwtClaimTypes.Scope);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task missing_token_should_error()
    {
        var param = new NameValueCollection();
            
        var result = await _subject.ValidateAsync(param, null);

        result.IsError.Should().Be(true);
        result.Error.Should().Be("missing_token");
        result.IsActive.Should().Be(false);
        result.Claims.Should().BeNull();
        result.Token.Should().BeNull();
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task invalid_token_should_return_inactive()
    {
        var param = new NameValueCollection()
        {
            { "token", "invalid" }
        };

        var result = await _subject.ValidateAsync(param, null);

        result.IsError.Should().Be(false);
        result.IsActive.Should().Be(false);
        result.Claims.Should().BeNull();
        result.Token.Should().Be("invalid");
    }
}