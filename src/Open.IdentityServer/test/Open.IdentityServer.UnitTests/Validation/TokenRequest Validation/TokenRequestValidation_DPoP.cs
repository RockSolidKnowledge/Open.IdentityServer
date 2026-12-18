// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using AwesomeAssertions;
using Moq;
using Open.IdentityServer.UnitTests.Validation.Setup;
using Open.IdentityServer.Models;
using Open.IdentityServer.Stores;
using Xunit;
using Open.IdentityServer.Services;
using Open.IdentityServer.Validation;

namespace Open.IdentityServer.UnitTests.Validation.TokenRequest_Validation;

public class TokenRequestValidation_DPoP
{
    
    private const string Category = "TokenRequest Validation - DPoP";

    private IAuthorizationCodeStore authorizationCodeStore = Mock.Of<IAuthorizationCodeStore>();
    private IRefreshTokenStore refreshTokenStore = Mock.Of<IRefreshTokenStore>();
    private IDPoPProofValidator dPoPProofValidator = Mock.Of<IDPoPProofValidator>();
    
    private IClientStore _clients = Factory.CreateClientStore();
    
    private TokenRequestValidator CreateSut() => Factory.CreateTokenRequestValidator(
        authorizationCodeStore: authorizationCodeStore,
        refreshTokenStore: refreshTokenStore,
        dPoPProofValidator: dPoPProofValidator);
    
    [Fact]
    [Trait("Category", Category)]
    public async Task DPoPProofValidationFails_ShouldFailWithResultError()
    {
        const string fakeValidationError = "fake-dpop-validation-error";
        Client client = await _clients.FindEnabledClientByIdAsync("codeclient");

        TokenRequestValidator sut = CreateSut();

        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Invalid(fakeValidationError));

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.AuthorizationCode },
            { OidcConstants.TokenRequest.Code, "fake-auth-code" },
            { OidcConstants.TokenRequest.RedirectUri, "https://server/cb" },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeTrue();
        result.Error.Should().Be(fakeValidationError);
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().BeNullOrWhiteSpace();
    }
    
    [Fact]
    [Trait("Category", Category)]
    public async Task ValidateRequestAsyncCalled_WithoutDPoPProof_AndClientRequiresDPoP_ShouldFailWithInvalidDPoPProof()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("codeclient");
        client.RequireDPoP = true;
        
        const string handle = "fake-code";

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.NotPresent);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.AuthorizationCode },
            { OidcConstants.TokenRequest.Code, handle },
            { OidcConstants.TokenRequest.RedirectUri, "https://server/cb" },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeTrue();
        result.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        result.ErrorDescription.Should().Contain(ValidationConstants.DPoPErrorDescriptions.ClientRequiresDPoPProof);
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().BeNullOrWhiteSpace();
    }

    //Auth Code Requests
    
    [Fact]
    [Trait("Category", Category)]
    public async Task AuthCode_Bound_WithoutDPoPProof_ShouldFailWithInvalidDPoPProof()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("codeclient");
        
        const string handle = "fake-code";
        const string boundThumbprint = "fake-dpop-key-thumbprint";
        AuthorizationCode code = new AuthorizationCode
        {
            CreationTime = DateTime.UtcNow,
            Subject = new IdentityServerUser("123").CreatePrincipal(),
            ClientId = client.ClientId,
            Lifetime = client.AuthorizationCodeLifetime,
            RedirectUri = "https://server/cb",
            RequestedScopes = new List<string>
            {
                "openid"
            },
            DPoPKeyThumbprint = boundThumbprint,
        };

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.NotPresent);
        
        Mock.Get(authorizationCodeStore)
            .Setup(x => x.GetAuthorizationCodeAsync(handle))
            .ReturnsAsync(code);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.AuthorizationCode },
            { OidcConstants.TokenRequest.Code, handle },
            { OidcConstants.TokenRequest.RedirectUri, "https://server/cb" },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeTrue();
        result.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        result.ErrorDescription.Should().Contain(ValidationConstants.DPoPErrorDescriptions.CantBeDowngradedToBearer);
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().BeNullOrWhiteSpace();
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task AuthCode_Bound_WithDPoPProof_AndThumbprintsMismatch_ShouldFailWithInvalidDPoPProof()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("codeclient");
        
        const string handle = "fake-code";
        const string boundThumbprint = "fake-dpop-key-thumbprint";
        AuthorizationCode code = new AuthorizationCode
        {
            CreationTime = DateTime.UtcNow,
            Subject = new IdentityServerUser("123").CreatePrincipal(),
            ClientId = client.ClientId,
            Lifetime = client.AuthorizationCodeLifetime,
            RedirectUri = "https://server/cb",
            RequestedScopes = new List<string>
            {
                "openid"
            },
            DPoPKeyThumbprint = boundThumbprint,
        };

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Valid("other-fake-dpop-key-thumbprint"));
        
        Mock.Get(authorizationCodeStore)
            .Setup(x => x.GetAuthorizationCodeAsync(handle))
            .ReturnsAsync(code);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.AuthorizationCode },
            { OidcConstants.TokenRequest.Code, handle },
            { OidcConstants.TokenRequest.RedirectUri, "https://server/cb" },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeTrue();
        result.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().Be("other-fake-dpop-key-thumbprint");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task AuthCode_Unbound_WithDPoPProof_ShouldPassValidation()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("codeclient");
        
        const string handle = "fake-code";
        AuthorizationCode code = new AuthorizationCode
        {
            CreationTime = DateTime.UtcNow,
            Subject = new IdentityServerUser("123").CreatePrincipal(),
            ClientId = client.ClientId,
            Lifetime = client.AuthorizationCodeLifetime,
            RedirectUri = "https://server/cb",
            RequestedScopes = new List<string>
            {
                "openid"
            },
        };

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Valid("other-fake-dpop-key-thumbprint"));
        
        Mock.Get(authorizationCodeStore)
            .Setup(x => x.GetAuthorizationCodeAsync(handle))
            .ReturnsAsync(code);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.AuthorizationCode },
            { OidcConstants.TokenRequest.Code, handle },
            { OidcConstants.TokenRequest.RedirectUri, "https://server/cb" },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeFalse();
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().Be("other-fake-dpop-key-thumbprint");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task AuthCode_Bound_WithDPoPProof_AndThumbprintsMatch_ShouldPassValidation()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("codeclient");
        
        const string handle = "fake-code";
        const string boundThumbprint = "fake-dpop-key-thumbprint";
        AuthorizationCode code = new AuthorizationCode
        {
            CreationTime = DateTime.UtcNow,
            Subject = new IdentityServerUser("123").CreatePrincipal(),
            ClientId = client.ClientId,
            Lifetime = client.AuthorizationCodeLifetime,
            RedirectUri = "https://server/cb",
            RequestedScopes = new List<string>
            {
                "openid"
            },
            DPoPKeyThumbprint = boundThumbprint,
        };

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Valid(boundThumbprint));
        
        Mock.Get(authorizationCodeStore)
            .Setup(x => x.GetAuthorizationCodeAsync(handle))
            .ReturnsAsync(code);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.AuthorizationCode },
            { OidcConstants.TokenRequest.Code, handle },
            { OidcConstants.TokenRequest.RedirectUri, "https://server/cb" },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeFalse();
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().Be(boundThumbprint);
    }

    //Refresh Token Requests

    [Fact]
    [Trait("Category", Category)]
    public async Task RefreshToken_Bound_WithoutDPoPProof_ShouldFailWithInvalidDPoPProof()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("roclient");
        
        string handle = "fake-refresh-token";
        const string boundThumbprint = "fake-dpop-key-thumbprint";
        RefreshToken refreshToken = new RefreshToken
        {
            Subject = new IdentityServerUser("foo").CreatePrincipal(),
            ClientId = "roclient",
            AuthorizedScopes = [
                "urn:valid.resource:Read", "urn:valid.resource:Write",
                "valid:Read", "valid:Write",
            ],
                
            Lifetime = 600,
            CreationTime = DateTime.UtcNow,
            DPoPKeyThumbprint = boundThumbprint,
        };

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.NotPresent);
        
        Mock.Get(refreshTokenStore)
            .Setup(x => x.GetRefreshTokenAsync(handle))
            .ReturnsAsync(refreshToken);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, "refresh_token" },
            { OidcConstants.TokenRequest.RefreshToken, handle },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());
        
        result.IsError.Should().BeTrue();
        result.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        result.ErrorDescription.Should().Contain(ValidationConstants.DPoPErrorDescriptions.CantBeDowngradedToBearer);
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().BeNullOrWhiteSpace();
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task RefreshToken_Bound_WithDPoPProof_AndConfidential_AndThumbprintsMismatch_ShouldPassValidation()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("roclient");
        
        string handle = "fake-refresh-token";
        const string boundThumbprint = "fake-dpop-key-thumbprint";
        RefreshToken refreshToken = new RefreshToken
        {
            Subject = new IdentityServerUser("foo").CreatePrincipal(),
            ClientId = "roclient",
            AuthorizedScopes = [
                "urn:valid.resource:Read", "urn:valid.resource:Write",
                "valid:Read", "valid:Write",
            ],
                
            Lifetime = 600,
            CreationTime = DateTime.UtcNow,
            DPoPKeyThumbprint = boundThumbprint,
        };

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Valid("other-dpop-key-thumbprint"));
        
        Mock.Get(refreshTokenStore)
            .Setup(x => x.GetRefreshTokenAsync(handle))
            .ReturnsAsync(refreshToken);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, "refresh_token" },
            { OidcConstants.TokenRequest.RefreshToken, handle },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());
        result.IsError.Should().BeFalse();
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().Be("other-dpop-key-thumbprint");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task RefreshToken_Bound_WithDPoPProof_AndPublic_AndThumbprintsMismatch_ShouldFailWithInvalidDPoPProof()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("roclient.public.dpop");
        
        string handle = "fake-refresh-token";
        const string boundThumbprint = "fake-dpop-key-thumbprint";
        RefreshToken refreshToken = new RefreshToken
        {
            Subject = new IdentityServerUser("foo").CreatePrincipal(),
            ClientId = "roclient.public.dpop",
            AuthorizedScopes = [
                "urn:valid.resource:Read", "urn:valid.resource:Write",
                "valid:Read", "valid:Write",
            ],
                
            Lifetime = 600,
            CreationTime = DateTime.UtcNow,
            DPoPKeyThumbprint = boundThumbprint,
        };

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Valid("other-dpop-key-thumbprint"));
        
        Mock.Get(refreshTokenStore)
            .Setup(x => x.GetRefreshTokenAsync(handle))
            .ReturnsAsync(refreshToken);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, "refresh_token" },
            { OidcConstants.TokenRequest.RefreshToken, handle },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());
        
        result.IsError.Should().BeTrue();
        result.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        result.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofDoesntMatchBound);
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().Be("other-dpop-key-thumbprint");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task RefreshToken_Unbound_WithDPoPProof_ShouldFailWithInvalidDPoPProof()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("roclient");
        
        string handle = "fake-refresh-token";
        RefreshToken refreshToken = new RefreshToken
        {
            Subject = new IdentityServerUser("foo").CreatePrincipal(),
            ClientId = "roclient",
            AuthorizedScopes = [
                "urn:valid.resource:Read", "urn:valid.resource:Write",
                "valid:Read", "valid:Write",
            ],
                
            Lifetime = 600,
            CreationTime = DateTime.UtcNow,
        };

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Valid("dpop-key-thumbprint"));
        
        Mock.Get(refreshTokenStore)
            .Setup(x => x.GetRefreshTokenAsync(handle))
            .ReturnsAsync(refreshToken);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, "refresh_token" },
            { OidcConstants.TokenRequest.RefreshToken, handle },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());
        
        result.IsError.Should().BeTrue();
        result.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        result.ErrorDescription.Should().Contain(ValidationConstants.DPoPErrorDescriptions.CantBeUpgradedToDPoP);
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().Be("dpop-key-thumbprint");
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task RefreshToken_Bound_WithDPoPProof_AndThumbprintsMatch_ShouldPassValidation()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("roclient");
        
        string handle = "fake-refresh-token";
        const string boundThumbprint = "fake-dpop-key-thumbprint";
        RefreshToken refreshToken = new RefreshToken
        {
            Subject = new IdentityServerUser("foo").CreatePrincipal(),
            ClientId = "roclient",
            AuthorizedScopes = [
                "urn:valid.resource:Read", "urn:valid.resource:Write",
                "valid:Read", "valid:Write",
            ],
                
            Lifetime = 600,
            CreationTime = DateTime.UtcNow,
            DPoPKeyThumbprint = boundThumbprint,
        };

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Valid(boundThumbprint));
        
        Mock.Get(refreshTokenStore)
            .Setup(x => x.GetRefreshTokenAsync(handle))
            .ReturnsAsync(refreshToken);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, "refresh_token" },
            { OidcConstants.TokenRequest.RefreshToken, handle },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeFalse();
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().Be(boundThumbprint);
    }
    
    //Client Credentials

    [Fact]
    [Trait("Category", Category)]
    public async Task ClientCredentials_WithoutDPoPProof_ShouldPassValidation()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("client");

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.NotPresent);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.ClientCredentials },
            { OidcConstants.TokenRequest.Scope, "urn:valid.resource:All" },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeFalse();
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().BeNullOrWhiteSpace();
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task ClientCredentials_WithoutDPoPProof_AndClientRequiresDPoP_ShouldPassValidation()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("client-dpop-req");

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.NotPresent);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.ClientCredentials },
            { OidcConstants.TokenRequest.Scope, "urn:valid.resource:All" },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeTrue();
        result.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        result.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.ClientRequiresDPoPProof);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task ClientCredentials_WithDPoPProof_ShouldPassValidation()
    {
        const string fakeThumbprint = "fake-dpop-key-thumbprint";
        Client client = await _clients.FindEnabledClientByIdAsync("client");

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Valid(fakeThumbprint));

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.ClientCredentials },
            { OidcConstants.TokenRequest.Scope, "urn:valid.resource:All" },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeFalse();
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().Be(fakeThumbprint);
    }
    
    //Device Code
    
    [Fact]
    [Trait("Category", Category)]
    public async Task DeviceCode_WithoutDPoPProof_ShouldPassValidation()
    {
        Client client = await _clients.FindClientByIdAsync("device_flow");

        TokenRequestValidator sut = CreateSut();

        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.NotPresent);

        NameValueCollection parameters = new NameValueCollection
        {
            {OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.DeviceCode},
            {"device_code", Guid.NewGuid().ToString()}
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());
        result.IsError.Should().BeFalse();
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().BeNullOrWhiteSpace();
    }
    
    [Fact]
    [Trait("Category", Category)]
    public async Task DeviceCode_WithDPoPProof_ShouldPassValidation()
    {
        const string fakeThumbprint = "fake-dpop-key-thumbprint";
        Client client = await _clients.FindClientByIdAsync("device_flow");

        TokenRequestValidator sut = CreateSut();

        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Valid(fakeThumbprint));

        NameValueCollection parameters = new NameValueCollection
        {
            {OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.DeviceCode},
            {"device_code", Guid.NewGuid().ToString()}
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());
        result.IsError.Should().BeFalse();
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().Be(fakeThumbprint);
    }
    
    // Password grant

    [Fact]
    [Trait("Category", Category)]
    public async Task Password_WithoutDPoPProof_ShouldPassValidation()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("roclient");
        TokenRequestValidator sut = CreateSut();

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.Password },
            { OidcConstants.TokenRequest.Scope, "resource" },
            { OidcConstants.TokenRequest.UserName, "bob_no_password" }
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeFalse();
        result.ValidatedRequest.UserName.Should().Be("bob_no_password");
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().BeNullOrWhiteSpace();
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Password_WithDPoPProof_ShouldPassValidation()
    {
        const string fakeThumbprint = "fake-dpop-key-thumbprint";
        Client client = await _clients.FindEnabledClientByIdAsync("roclient");

        TokenRequestValidator sut = CreateSut();

        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Valid(fakeThumbprint));

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.Password },
            { OidcConstants.TokenRequest.Scope, "resource" },
            { OidcConstants.TokenRequest.UserName, "bob_no_password" }
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeFalse();
        result.ValidatedRequest.UserName.Should().Be("bob_no_password");
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().Be(fakeThumbprint);
    }
    
    //Extended Grant

    [Fact]
    [Trait("Category", Category)]
    public async Task Extended_WithoutDPoPProof_ShouldPassValidation()
    {
        Client client = await _clients.FindEnabledClientByIdAsync("customgrantclient");

        TokenRequestValidator sut = CreateSut();

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, "custom_grant" },
            { OidcConstants.TokenRequest.Scope, "resource" }
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeFalse();
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().BeNullOrWhiteSpace();
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task Extended_WithDPoPProof_ShouldPassValidation()
    {
        const string fakeThumbprint = "fake-dpop-key-thumbprint";
        Client client = await _clients.FindEnabledClientByIdAsync("customgrantclient");

        TokenRequestValidator sut = CreateSut();

        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Valid(fakeThumbprint));

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, "custom_grant" },
            { OidcConstants.TokenRequest.Scope, "resource" }
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult());

        result.IsError.Should().BeFalse();
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().Be(fakeThumbprint);
    }
    
    // When existing Confirmation value (e.g. MTLS Used)
    
    [Fact]
    [Trait("Category", Category)]
    public async Task ClientCredentials_WithoutDPoPProof_AndExistingConfirmationValue_ShouldPassValidationPreservingConfirmation()
    {
        const string existingCnf = "{\"x5t#S256\": \"bwcK0esc3ACC3DB2Y5_lESsXE8o9ltc05O89jdN-dg2\"}";
        Client client = await _clients.FindEnabledClientByIdAsync("client");

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.NotPresent);

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.ClientCredentials },
            { OidcConstants.TokenRequest.Scope, "urn:valid.resource:All" },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult(confirmation: existingCnf));

        result.IsError.Should().BeFalse();
        result.ValidatedRequest.Confirmation.Should().Be(existingCnf);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task ClientCredentials_WithDPoPProof_AndExistingConfirmationValue_ShouldPassValidationWithDPoPConfirmationReplacingExisting()
    {
        const string existingCnf = "{\"x5t#S256\": \"bwcK0esc3ACC3DB2Y5_lESsXE8o9ltc05O89jdN-dg2\"}";
        const string fakeThumbprint = "fake-dpop-key-thumbprint";
        Client client = await _clients.FindEnabledClientByIdAsync("client");

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Valid(fakeThumbprint));

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.ClientCredentials },
            { OidcConstants.TokenRequest.Scope, "urn:valid.resource:All" },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult(confirmation: existingCnf));

        result.IsError.Should().BeFalse();
        result.ValidatedRequest.ValidatedDPoPProofThumbprint.Should().Be(fakeThumbprint);
        
        result.ValidatedRequest.Confirmation.Should().NotBeNullOrEmpty();
        var cnfClaim = JsonSerializer.Deserialize<Dictionary<string, string>>(result.ValidatedRequest.Confirmation);
        cnfClaim.Should().ContainKey("jkt").WhoseValue.Should().Be(fakeThumbprint);
    }

    [Fact]
    [Trait("Category", Category)]
    public async Task ClientCredentials_WithInvalidDPoPProof_AndExistingConfirmationValue_ShouldFailValidation()
    {
        const string existingCnf = "{\"x5t#S256\": \"bwcK0esc3ACC3DB2Y5_lESsXE8o9ltc05O89jdN-dg2\"}";
        Client client = await _clients.FindEnabledClientByIdAsync("client");

        TokenRequestValidator sut = CreateSut();
        
        Mock.Get(dPoPProofValidator)
            .Setup(x => x.ValidateProof(client))
            .ReturnsAsync(DPoPProofValidationResult.Invalid());

        NameValueCollection parameters = new NameValueCollection
        {
            { OidcConstants.TokenRequest.GrantType, OidcConstants.GrantTypes.ClientCredentials },
            { OidcConstants.TokenRequest.Scope, "urn:valid.resource:All" },
        };

        TokenRequestValidationResult result = await sut.ValidateRequestAsync(parameters, client.ToValidationResult(confirmation: existingCnf));

        result.IsError.Should().BeTrue();
        result.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        result.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DefaultErrorMessage);
    }
}