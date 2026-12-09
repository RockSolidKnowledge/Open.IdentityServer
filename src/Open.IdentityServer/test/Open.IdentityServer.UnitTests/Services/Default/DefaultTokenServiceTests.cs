// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Modified by Rock Solid Knowledge Ltd. Copyright in modifications 2026, Rock Solid Knowledge Ltd.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Open.IdentityServer.UnitTests.Common;
using Open.IdentityServer.Configuration;
using Open.IdentityServer.Models;
using Open.IdentityServer.Services;
using Open.IdentityServer.Validation;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Open.IdentityServer;
using Xunit;

namespace Open.IdentityServer.UnitTests.Services.Default;

public class DefaultTokenServiceTests
{
    private DefaultTokenService _subject;

    private MockClaimsService _mockClaimsService = new MockClaimsService();
    private MockReferenceTokenStore _mockReferenceTokenStore = new MockReferenceTokenStore();
    private MockTokenCreationService _mockTokenCreationService = new MockTokenCreationService();
    private DefaultHttpContext _httpContext = new DefaultHttpContext();
    private MockSystemClock _mockSystemClock = new MockSystemClock();
    private MockKeyMaterialService _mockKeyMaterialService = new MockKeyMaterialService();
    private IdentityServerOptions _options = new IdentityServerOptions();
    private Mock<ITelemetryService> _telemetry = new();
    private Mock<ITrace> _trace = new();

    public DefaultTokenServiceTests()
    {
        _options.IssuerUri = "https://test.identityserver.io";

        var svcs = new ServiceCollection();
        svcs.AddSingleton(_options);
        _httpContext.RequestServices = svcs.BuildServiceProvider();

        _subject = CreateSubject(_mockSystemClock);
    }

    private DefaultTokenService CreateSubject(TimeProvider clock)
    {
        return new DefaultTokenService(
            _mockClaimsService,
            _mockReferenceTokenStore,
            _mockTokenCreationService,
            new HttpContextAccessor { HttpContext = _httpContext },
            clock,
            _mockKeyMaterialService,
            _options,
            _telemetry.Object,
            TestLogger.Create<DefaultTokenService>());
    }

    [Fact]
    public async Task CreateAccessTokenAsync_should_include_aud_for_each_ApiResource()
    {
        var request = new TokenCreationRequest { 
            ValidatedResources = new ResourceValidationResult()
            {
                Resources = new Resources()
                {
                    ApiResources = 
                    {
                        new ApiResource("api1"){ Scopes = { "scope1" }, RequireResourceIndicator = true },
                        new ApiResource("api2"){ Scopes = { "scope2" } },
                        new ApiResource("api3"){ Scopes = { "scope3" } },
                    },
                },
                ParsedScopes =
                {
                    new ParsedScopeValue("scope1"),
                    new ParsedScopeValue("scope2"),
                    new ParsedScopeValue("scope3"),
                }
            },
            ValidatedRequest = new ValidatedRequest()
            {
                Client = new Client { }
            },
            ResourceIndicatorsUsed = true,
        };

        var result = await _subject.CreateAccessTokenAsync(request);

        result.Audiences.Count.Should().Be(3);
        result.Audiences.Should().BeEquivalentTo("api1", "api2", "api3");
    }

    [Fact]
    public async Task CreateAccessTokenAsync_WhenResourceIndicatorsNotSpecified_ShouldOnlyIncludeApiResourceInAudienceThatDontRequireThem()
    {
        var request = new TokenCreationRequest { 
            ValidatedResources = new ResourceValidationResult()
            {
                Resources = new Resources()
                {
                    ApiResources = 
                    {
                        new ApiResource("api1"){ Scopes = { "scope1" }, RequireResourceIndicator = true },
                        new ApiResource("api2"){ Scopes = { "scope2" } },
                        new ApiResource("api3"){ Scopes = { "scope3" } },
                    },
                },
                ParsedScopes =
                {
                    new ParsedScopeValue("scope1"),
                    new ParsedScopeValue("scope2"),
                    new ParsedScopeValue("scope3"),
                }
            },
            ValidatedRequest = new ValidatedRequest()
            {
                Client = new Client { }
            },
            ResourceIndicatorsUsed = false,
        };

        var result = await _subject.CreateAccessTokenAsync(request);

        result.Audiences.Count.Should().Be(2);
        result.Audiences.Should().BeEquivalentTo("api2", "api3");
    }

    [Fact]
    public async Task CreateAccessTokenAsync_when_no_apiresources_should_not_include_any_aud()
    {
        var request = new TokenCreationRequest
        {
            ValidatedResources = new ResourceValidationResult()
            {
                Resources = new Resources()
                {
                    ApiScopes =
                    {
                        new ApiScope("scope1"),
                        new ApiScope("scope2"),
                        new ApiScope("scope3"),
                    },
                },
                ParsedScopes =
                {
                    new ParsedScopeValue("scope1"),
                    new ParsedScopeValue("scope2"),
                    new ParsedScopeValue("scope3"),
                }
            },
            ValidatedRequest = new ValidatedRequest()
            {
                Client = new Client { }
            }
        };

        var result = await _subject.CreateAccessTokenAsync(request);

        result.Audiences.Count.Should().Be(0);
    }


    [Fact]
    public async Task CreateAccessTokenAsync_when_no_session_should_not_include_sid()
    {
        var request = new TokenCreationRequest
        {
            ValidatedResources = new ResourceValidationResult(),
            ValidatedRequest = new ValidatedRequest()
            {
                Client = new Client { },
                SessionId = null
            }
        };

        var result = await _subject.CreateAccessTokenAsync(request);

        result.Claims.SingleOrDefault(x => x.Type == JwtClaimTypes.SessionId).Should().BeNull();
    }
    
    [Fact]
    public async Task CreateAccessTokenAsync_when_session_should_include_sid()
    {
        var request = new TokenCreationRequest
        {
            ValidatedResources = new ResourceValidationResult(),
            ValidatedRequest = new ValidatedRequest()
            {
                Client = new Client { },
                SessionId = "123"
            }
        };

        var result = await _subject.CreateAccessTokenAsync(request);

        result.Claims.SingleOrDefault(x => x.Type == JwtClaimTypes.SessionId).Value.Should().Be("123");
    }

    [Fact]
    public async Task CreateAccessTokenAsync_WhenClockMovesBetweenReads_ShouldMatchIatToCreationTime()
    {
        // every read moves the clock on, so separate reads give different seconds
        var subject = CreateSubject(new FakeTimeProvider { AutoAdvanceAmount = TimeSpan.FromSeconds(1) });

        var request = new TokenCreationRequest
        {
            ValidatedResources = new ResourceValidationResult(),
            ValidatedRequest = new ValidatedRequest()
            {
                Client = new Client { }
            }
        };

        var result = await subject.CreateAccessTokenAsync(request);

        result.Claims.Single(x => x.Type == JwtClaimTypes.IssuedAt).Value
            .Should().Be(new DateTimeOffset(result.CreationTime).ToUnixTimeSeconds().ToString());
    }

    [Fact]
    public async Task CreateIdentityTokenAsync_WhenClockMovesBetweenReads_ShouldMatchIatToCreationTime()
    {
        _mockKeyMaterialService.SigningCredentials.Add(
            new SigningCredentials(CryptoHelper.CreateRsaSecurityKey(), "RS256"));

        // every read moves the clock on, so separate reads give different seconds
        var subject = CreateSubject(new FakeTimeProvider { AutoAdvanceAmount = TimeSpan.FromSeconds(1) });

        var request = new TokenCreationRequest
        {
            ValidatedResources = new ResourceValidationResult(),
            ValidatedRequest = new ValidatedRequest()
            {
                Client = new Client { }
            }
        };

        var result = await subject.CreateIdentityTokenAsync(request);

        result.Claims.Single(x => x.Type == JwtClaimTypes.IssuedAt).Value
            .Should().Be(new DateTimeOffset(result.CreationTime).ToUnixTimeSeconds().ToString());
    }

    [Fact]
    public async Task CreateIdentityTokenAsync_WhenCalled_ShouldInitiateTelemetryTrace()
    {
        _telemetry.Setup(t => t.Trace(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<string>()))
            .Returns(_trace.Object);
        
        _mockKeyMaterialService.SigningCredentials.Add(
            new SigningCredentials(CryptoHelper.CreateRsaSecurityKey(), "RS256"));

        var request = new TokenCreationRequest
        {
            ValidatedResources = new ResourceValidationResult(),
            ValidatedRequest = new ValidatedRequest()
            {
                Client = new Client { },
            }
        };

        await _subject.CreateIdentityTokenAsync(request);

        _telemetry.Verify(t => t.Trace(
            TelemetryConstants.TraceCategories.Services,
            _subject,
            "CreateIdentityTokenAsync"));
        _trace.Verify(t => t.Dispose(), Times.Once);
    }

    [Fact]
    public async Task CreateAccessTokenAsync_WhenCalled_ShouldInitiateTelemetryTrace()
    {
        _telemetry.Setup(t => t.Trace(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<string>()))
            .Returns(_trace.Object);
        
        var request = new TokenCreationRequest
        {
            ValidatedResources = new ResourceValidationResult(),
            ValidatedRequest = new ValidatedRequest()
            {
                Client = new Client { },
            }
        };

        await _subject.CreateAccessTokenAsync(request);
        
        _telemetry.Verify(t => t.Trace(
            TelemetryConstants.TraceCategories.Services,
            _subject,
            "CreateAccessTokenAsync"));
        _trace.Verify(t => t.Dispose(), Times.Once);
    }

    [Fact]
    public async Task CreateSecurityTokenAsync_WhenCalled_ShouldInitiateTelemetryTrace()
    {
        _telemetry.Setup(t => t.Trace(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<string>()))
            .Returns(_trace.Object);
        
        var token = new Token(OidcConstants.TokenTypes.AccessToken)
        {
            AccessTokenType = AccessTokenType.Jwt
        };

        await _subject.CreateSecurityTokenAsync(token);

        _telemetry.Verify(t => t.Trace(
            TelemetryConstants.TraceCategories.Services,
            _subject,
            "CreateSecurityTokenAsync"));
        _trace.Verify(t => t.Dispose(), Times.Once);
    }

    [Theory]
    [InlineData("access-token", null)]
    [InlineData(null, "code")]
    public async Task CreateIdentityTokenAsync_WithMlDsa_ForAuthorizeRequestThatRequiresAHash_ShouldThrow(
        string accessTokenToHash, string authorizationCodeToHash)
    {
        // A custom authorize response generator that skips the refusal must fail rather than issue a token without the hash.
        _mockKeyMaterialService.SigningCredentials.Add(new SigningCredentials(CryptoHelper.CreateRsaSecurityKey(), SecurityAlgorithms.MlDsa65));
        var request = new TokenCreationRequest
        {
            ValidatedResources = new ResourceValidationResult(),
            ValidatedRequest = new ValidatedAuthorizeRequest { Client = new Client() },
            AccessTokenToHash = accessTokenToHash,
            AuthorizationCodeToHash = authorizationCodeToHash
        };

        var act = () => _subject.CreateIdentityTokenAsync(request);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*requires at_hash or c_hash*");
    }

    [Fact]
    public async Task CreateIdentityTokenAsync_WithMlDsa_ForAuthorizeRequestWithoutHashes_ShouldNotThrow()
    {
        _mockKeyMaterialService.SigningCredentials.Add(new SigningCredentials(CryptoHelper.CreateRsaSecurityKey(), SecurityAlgorithms.MlDsa65));
        var request = new TokenCreationRequest
        {
            ValidatedResources = new ResourceValidationResult(),
            ValidatedRequest = new ValidatedAuthorizeRequest { Client = new Client() },
            StateHash = "state-hash"
        };

        var token = await _subject.CreateIdentityTokenAsync(request);

        token.Claims.Should().NotContain(c => c.Type == JwtClaimTypes.StateHash);
    }

    [Fact]
    public async Task CreateIdentityTokenAsync_WithMlDsa_ForTokenRequest_ShouldOmitHashClaims()
    {
        _mockKeyMaterialService.SigningCredentials.Add(new SigningCredentials(CryptoHelper.CreateRsaSecurityKey(), SecurityAlgorithms.MlDsa65));
        var request = new TokenCreationRequest
        {
            ValidatedResources = new ResourceValidationResult(),
            ValidatedRequest = new ValidatedTokenRequest { Client = new Client() },
            AccessTokenToHash = "access-token",
            AuthorizationCodeToHash = "code",
            StateHash = "state-hash"
        };

        var token = await _subject.CreateIdentityTokenAsync(request);

        token.Claims.Select(c => c.Type).Should().NotContain(
            [JwtClaimTypes.AccessTokenHash, JwtClaimTypes.AuthorizationCodeHash, JwtClaimTypes.StateHash]);
    }
}