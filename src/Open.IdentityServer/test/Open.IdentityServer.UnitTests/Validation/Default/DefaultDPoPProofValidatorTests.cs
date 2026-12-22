// Copyright (c) 2026, Rock Solid Knowledge 
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Open.IdentityServer.Configuration;
using Open.IdentityServer.Models;
using Open.IdentityServer.Services;
using Open.IdentityServer.Test.Utilities;
using Open.IdentityServer.Validation;
using Open.IdentityServer.Validation.Default;
using Xunit;
using JsonWebKey = Microsoft.IdentityModel.Tokens.JsonWebKey;
using TokenValidationResult = Open.IdentityServer.Validation.TokenValidationResult;

namespace Open.IdentityServer.UnitTests.Validation.Default;

public class DefaultDPoPProofValidatorTests
{
    private IHttpContextAccessor contextAccessor = Mock.Of<IHttpContextAccessor>();
    private IReplayCache replayCache = Mock.Of<IReplayCache>();
    private IDataProtectionProvider dataProtectionProvider = Mock.Of<IDataProtectionProvider>();
    private MockDataProtector dataProtector = new();
    private FakeTimeProvider timeProvider = new();
    private MockLogger<DefaultDPoPProofValidator> logger = new();

    private IdentityServerOptions fakeOptions = new();

    private HttpContext fakeContext = new DefaultHttpContext();
    
    private DPoPProofGenerator proofGenerator;

    private DateTimeOffset fakeNow = new(2026, 01, 01, 12, 30, 0, TimeSpan.Zero);
    private Client fakeClient = new();
    
    private DefaultDPoPProofValidator CreateSut() => new(contextAccessor, replayCache, dataProtectionProvider, fakeOptions, timeProvider, logger);

    public DefaultDPoPProofValidatorTests()
    {
        fakeOptions = new IdentityServerOptions();
        proofGenerator = new DPoPProofGenerator();
        timeProvider.SetUtcNow(fakeNow);
        
        Mock.Get(dataProtectionProvider)
            .Setup(x => x.CreateProtector(DataProtectionConstants.DPoPNoncePurpose))
            .Returns(dataProtector);
        
        Mock.Get(contextAccessor)
            .SetupGet(x => x.HttpContext)
            .Returns(fakeContext);
    }

    [Fact]
    public async Task ValidateProof_WhenHttpHeaderMissing_AndClientRequiresProof_RequestHttpRequestParEndpoint_ShouldReturnTrue_WithNullThumbprint()
    {
        SetupClient(requireDpop: true);
        SetupHttpRequest(path: Constants.ProtocolRoutePaths.PushedAuthorizationRequest);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeFalse();
        actual.Thumbprint.Should().BeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ValidateProof_WhenHttpHeaderMissing_ShouldReturnTrue_WithNullThumbprint()
    {
        SetupClient();
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeFalse();
        actual.Thumbprint.Should().BeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ValidateProof_WhenProofIsUnreadable_ShouldReturnFalse_WithNullThumbprint()
    {
        SetupClient();
        
        var sut = CreateSut();

        fakeContext.Request.Headers[OidcConstants.HttpHeaders.DPoP] = new StringValues([
            "fake.dpop.proof",
        ]);

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenMalformed);
    }

    [Fact]
    public async Task ValidateProof_WhenMultipleHttpHeaders_ShouldReturnFalse_WithInvalidDPoPProofError()
    {
        SetupClient(requireDpop: true);
        SetupHttpRequest();

        fakeContext.Request.Headers[OidcConstants.HttpHeaders.DPoP] = new StringValues([
            "fake_header_a", "fake_header_b",
        ]);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.MultipleDPoPHeadersPresent);
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndNonceMissingWhenRequired_ShouldFail_WithUseNonce_AndSetDPoPNonceHeader()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";
        
        var key = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: key, iat: timeProvider.GetUtcNow());
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Nonce);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.UseDPoPNonce);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenNonceClaimMissing);

        ValidateNonceHeaderAdded();
    }
    
    [Theory]
    [InlineData(5, 7, 30, 6)]   // nonce in the future, within iat skew
    [InlineData(5, 7, 30, 20)]  // nonce in the future, beyond iat skew
    [InlineData(5, 7, 30, -36)] // expired nonce, within iat skew
    [InlineData(5, 7, 30, -56)] // expired nonce, beyond iat skew
    public async Task ValidateProof_WhenHttpHeaderPresent_AndInvalidNoncePresent_ShouldFail_WithInvalidDPoPProof(int nonceSkew, int iatSkew, int timeToLive, int nonceDiff)
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        fakeOptions.DPoP.ProofTokenValidityDuration = TimeSpan.FromSeconds(timeToLive);
        fakeOptions.DPoP.ServerClockSkew = TimeSpan.FromSeconds(nonceSkew);

        DateTimeOffset iat = fakeNow.AddSeconds(-10);
        string testNonce = dataProtector.GenerateFakeProtectedData(fakeNow.AddSeconds(nonceDiff).ToUnixTimeSeconds().ToString());
        
        var key = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: key, iat: iat, nonce: testNonce);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Nonce, iatClockSkew: iatSkew);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.UseDPoPNonce);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenNonceClaimInvalid);

        ValidateNonceHeaderAdded();
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndNonceUnprotectFails_ShouldFail_WithInvalidDPoPProof()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        DateTimeOffset iat = fakeNow.AddSeconds(10);
        string testNonce = "invalid_nonce";
        
        var key = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: key, iat: iat, nonce: testNonce);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Nonce);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.UseDPoPNonce);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenNonceClaimInvalid);

        ValidateNonceHeaderAdded();
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndNonceUnprotectThrows_ShouldFail_WithInvalidDPoPProof()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        DateTimeOffset iat = fakeNow.AddSeconds(10);
        string testNonce = "invalid_nonce";

        Mock.Get(dataProtector.dataProtector)
            .Setup(x => x.Unprotect(It.IsAny<byte[]>()))
            .Throws(new Exception("FAKE UNPROTECT EXCEPTION"));
        
        var key = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: key, iat: iat, nonce: testNonce);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Nonce);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.UseDPoPNonce);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenNonceClaimInvalid);

        ValidateNonceHeaderAdded();
    }
    
    [Theory]
    [InlineData(5, 7, 30, 6)]   // iat in the future, within nonce skew
    [InlineData(5, 7, 30, 20)]  // iat in the future, beyond nonce skew
    [InlineData(5, 7, 30, -36)] // expired iat, within nonce skew
    [InlineData(5, 7, 30, -56)] // expired iat, beyond nonce skew
    public async Task ValidateProof_WhenHttpHeaderPresent_AndValidationModeIat_WhenIatTooOld_ShouldFail_WithInvalidDPoPProof(int iatSkew, int nonceSkew, int timeToLive, int iatDiff)
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        fakeOptions.DPoP.ProofTokenValidityDuration = TimeSpan.FromSeconds(timeToLive);
        fakeOptions.DPoP.ServerClockSkew = TimeSpan.FromSeconds(nonceSkew);
        
        DateTimeOffset iat = fakeNow.AddSeconds(iatDiff);
        
        var key = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: key, iat: iat);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat, iatClockSkew: iatSkew);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenIatClaimInvalid);
    }
    
    [Theory]
    [InlineData(DPoPTokenExpirationValidationMode.Custom)]
    [InlineData(DPoPTokenExpirationValidationMode.Iat)]
    [InlineData(DPoPTokenExpirationValidationMode.Nonce)]
    [InlineData(DPoPTokenExpirationValidationMode.IatAndNonce)]
    public async Task ValidateProof_WhenHttpHeaderPresent_WhenIatMissing_ShouldFail_WithInvalidDPoPProof(DPoPTokenExpirationValidationMode validationMode)
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";
        
        var key = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: key, iat: null);
        
        SetupClient(requireDpop: true, validationMode: validationMode);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenIatClaimMissing);
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndJtiReplayDetected_ShouldFail_WithInvalidDPoPProof()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-10);

        //TODO: Update IReplay Cache to Support Atomic Operations
        Mock.Get(replayCache)
            .Setup(x => x.ExistsAsync(IdentityServerConstants.ReplayCachePurposes.DPoPJti, testJti))
            .ReturnsAsync(true);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: testKey, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenReplayDetected);
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndSignatureInvalid_ShouldFail_WithInvalidDPoPProof()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(10);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var otherTestKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: testKey, headerKey: otherTestKey, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenValidationFailed);
    }
    
    [Theory]
    [InlineData("GET", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHtmClaimInvalid)]
    [InlineData("PUT", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHtmClaimInvalid)]
    [InlineData("invalid_method", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHtmClaimInvalid)]
    [InlineData("Post", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHtmClaimInvalid)]
    [InlineData("pOSt", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHtmClaimInvalid)]
    [InlineData(null, ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenMissingHtmOrHtu)]
    [InlineData("", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenMissingHtmOrHtu)]
    [InlineData(" ", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenMissingHtmOrHtu)]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndHtmInvalid_ShouldFail_WithInvalidDPoPProof(string htm, string expectedError)
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-1);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, htm, signingKey: testKey, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(expectedError);
    }
    
    [Theory]
    [InlineData("https://open.identityserver.com/TOKEN", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHtuClaimInvalid)]
    [InlineData("https://open.identityserver.com/authorise", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHtuClaimInvalid)]
    [InlineData("https://samle.site.com/token", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHtuClaimInvalid)]
    [InlineData(null, ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenMissingHtmOrHtu)]
    [InlineData("", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenMissingHtmOrHtu)]
    [InlineData(" ", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenMissingHtmOrHtu)]
    [InlineData("token", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHtuClaimInvalid)]
    [InlineData("https://[invalid", ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHtuClaimInvalid)]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndHtuInvalid_ShouldFail_WithInvalidDPoPProof(string htu, string expectedError)
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-1);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(htu, method, signingKey: testKey, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(expectedError);
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndKeyInHeaderContainsPrivateKey_ShouldFail()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(10);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: testKey, iat: testIat, jti: testJti, includeWholeKey: true);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHeaderJwkContainsPrivateKey);
    }
    
    [Theory]
    [InlineData(true, false, false, false, false, false)]
    [InlineData(false, true, false, false, false, false)]
    [InlineData(false, false, true, false, false, false)]
    [InlineData(false, false, false, true, false, false)]
    [InlineData(false, false, false, false, true, false)]
    [InlineData(false, false, false, false, false, true)]
    [InlineData(true, false, true, false, false, true)]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndKeyInHeaderContainsPartialRsaPrivateKey_ShouldFail(bool d, bool dp, bool dq, bool p, bool q, bool qi)
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-1);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey(SecurityAlgorithms.RsaSha256);

        JsonWebKey testJwk = JsonWebKeyConverter.ConvertFromSecurityKey(testKey);
        
        var privateMembers = new Dictionary<string, object>();
        if (d)  privateMembers.Add("d", testJwk.D);
        if (dp) privateMembers.Add("dp", testJwk.DP);
        if (dq) privateMembers.Add("dq", testJwk.DQ);
        if (p)  privateMembers.Add("p", testJwk.P);
        if (q)  privateMembers.Add("q", testJwk.Q);
        if (qi) privateMembers.Add("qi", testJwk.QI);

        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: testKey, iat: testIat, jti: testJti, signingAlg: SecurityAlgorithms.RsaSha256, partialPrivate: privateMembers);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHeaderJwkContainsPrivateKey);
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndJwkTypeIsUnsupported_ShouldFail()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-1);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey(SecurityAlgorithms.RsaSha256);
        
        var privateMembers = new Dictionary<string, object> { { "kty", "InvalidKeyTyp" } };

        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: testKey, iat: testIat, jti: testJti, signingAlg: SecurityAlgorithms.RsaSha256, partialPrivate: privateMembers);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHeaderJwkUnsupportedTypeFailed);
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndJwkFailsToDeserializeToJsonWebKey_ShouldFail()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-1);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey(SecurityAlgorithms.RsaSha256);
        
        var privateMembers = new Dictionary<string, object> { { "n", 123_456 } };

        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: testKey, iat: testIat, jti: testJti, signingAlg: SecurityAlgorithms.RsaSha256, partialPrivate: privateMembers);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHeaderJwkParsingFailed);
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndValidatedAccessTokenPresent_WithMissingAth_ShouldFail_WithInvalidDPoPProof()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";
        const string fakeAccessTokenJwt = "hjfahfdalkhfkfjhskldjfsdf.fsksjdfhjksdhfhdsfkhsdfkjhsjkfhsdkjf.sdfghksdjfhjsdhkfjhdsfkjhsd";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-10);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: testKey, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);

        TokenValidationResult tokenValidationResult = new TokenValidationResult
        {
            Jwt = fakeAccessTokenJwt,
            Claims = [ new Claim("cnf", $"{{\"jtk\":\"{DPoPProofGenerator.Thumprint(testKey)}\"}}") ],
        };
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient, tokenValidationResult);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenAthClaimMissing);
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndValidatedAccessTokenPresent_WithAthMistmatch_ShouldFail_WithInvalidDPoPProof()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";
        const string fakeAccessTokenJwt = "hjfahfdalkhfkfjhskldjfsdf.fsksjdfhjksdhfhdsfkhsdfkjhsjkfhsdkjf.sdfghksdjfhjsdhkfjhdsfkjhsd";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-10);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: testKey, iat: testIat, jti: testJti, accessToken: "incorrect.access.token");
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);

        TokenValidationResult tokenValidationResult = new TokenValidationResult
        {
            Jwt = fakeAccessTokenJwt,
            Claims = [ new Claim("cnf", $"{{\"jtk\":\"{DPoPProofGenerator.Thumprint(testKey)}\"}}") ],
        };
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient, tokenValidationResult);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenAthClaimInvalid);
    }
    
    [Theory]
    [InlineData("plain text", ValidationConstants.DPoPErrorDescriptions.DPoPAccessTokenCnfClaimInvalid)]
    [InlineData("{invalid: json}", ValidationConstants.DPoPErrorDescriptions.DPoPAccessTokenCnfClaimInvalid)]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndValidatedAccessTokenPresent_WithConfirmationClaimMalformed_ShouldFail_WithInvalidDPoPProof(string confirmationClaimValue, string expectedError)
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";
        const string fakeAccessTokenJwt = "hjfahfdalkhfkfjhskldjfsdf.fsksjdfhjksdhfhdsfkhsdfkjhsjkfhsdkjf.sdfghksdjfhjsdhkfjhdsfkjhsd";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-10);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: testKey, iat: testIat, jti: testJti, accessToken: fakeAccessTokenJwt);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);

        TokenValidationResult tokenValidationResult = new TokenValidationResult
        {
            Jwt = fakeAccessTokenJwt,
            Claims = [ new Claim(JwtClaimTypes.Confirmation, confirmationClaimValue) ],
        };
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient, tokenValidationResult);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(expectedError);
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndValidatedAccessTokenPresent_WithThumbprintMismatch_ShouldFail_WithInvalidDPoPProof()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";
        const string fakeAccessTokenJwt = "hjfahfdalkhfkfjhskldjfsdf.fsksjdfhjksdhfhdsfkhsdfkjhsjkfhsdkjf.sdfghksdjfhjsdhkfjhdsfkjhsd";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-10);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: testKey, iat: testIat, jti: testJti, accessToken: fakeAccessTokenJwt);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);

        TokenValidationResult tokenValidationResult = new TokenValidationResult
        {
            Jwt = fakeAccessTokenJwt,
            Claims = [ new Claim(JwtClaimTypes.Confirmation, $"{{\"{JwtClaimTypes.ConfirmationMethods.JwkThumbprint}\":\"FAKETHUMBPRINT\"}}") ],
        };
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient, tokenValidationResult);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPAccessTokenCnfClaimInvalid);
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndValidatedAccessTokenPresent_WhenDPoPCnfClaimDuplicated_ShouldFail_WithInvalidDPoPProof()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";
        const string fakeAccessTokenJwt = "hjfahfdalkhfkfjhskldjfsdf.fsksjdfhjksdhfhdsfkhsdfkjhsjkfhsdkjf.sdfghksdjfhjsdhkfjhdsfkjhsd";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-10);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: testKey, iat: testIat, jti: testJti, accessToken: fakeAccessTokenJwt);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);

        TokenValidationResult tokenValidationResult = new TokenValidationResult
        {
            Jwt = fakeAccessTokenJwt,
            Claims = [ 
                new Claim(JwtClaimTypes.Confirmation, $"{{\"{JwtClaimTypes.ConfirmationMethods.JwkThumbprint}\":\"{DPoPProofGenerator.Thumprint(testKey)}\"}}"),
                new Claim(JwtClaimTypes.Confirmation, $"{{\"{JwtClaimTypes.ConfirmationMethods.JwkThumbprint}\":\"{DPoPProofGenerator.Thumprint(testKey)}\"}}")
            ],
        };
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient, tokenValidationResult);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Be(ValidationConstants.DPoPErrorDescriptions.DPoPAccessTokenCnfClaimInvalid);
    }
    
    [Fact]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndValidatedAccessTokenPresent_WhenAthValidAndThumbprintsMatch_ShouldPass_ReturningKeyThumbprint()
    {
        const string method = "POST";
        const string requestUrl = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";
        const string fakeAccessTokenJwt = "hjfahfdalkhfkfjhskldjfsdf.fsksjdfhjksdhfhdsfkhsdfkjhsjkfhsdkjf.sdfghksdjfhjsdhkfjhdsfkjhsd";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-10);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(requestUrl, method, signingKey: testKey, iat: testIat, jti: testJti, accessToken: fakeAccessTokenJwt);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);

        TokenValidationResult tokenValidationResult = new TokenValidationResult
        {
            Jwt = fakeAccessTokenJwt,
            Claims = [ new Claim(JwtClaimTypes.Confirmation, $"{{\"{JwtClaimTypes.ConfirmationMethods.JwkThumbprint}\":\"{DPoPProofGenerator.Thumprint(testKey)}\"}}") ],
        };
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient, tokenValidationResult);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeFalse();
        actual.Thumbprint.Should().Be(DPoPProofGenerator.Thumprint(testKey));
    }
    
    [Theory]
    [InlineData("open.identityserver.com",Constants.ProtocolRoutePaths.Token, "POST", "https://open.identityserver.com/connect/token")]
    [InlineData("open.identityserver.com", Constants.ProtocolRoutePaths.Token, "POST", "https://open.identityserver.com/connect/token?param=val")]
    [InlineData("open.identityserver.com",Constants.ProtocolRoutePaths.Token, "POST", "https://open.identityserver.com/connect/token#frag")]
    [InlineData("open.identityserver.com:4001",Constants.ProtocolRoutePaths.Token, "POST", "https://open.identityserver.com:4001/connect/token")]
    [InlineData("open.identityserver.com",Constants.ProtocolRoutePaths.Token, "POST", "https://open.identityserver.com/./connect/../connect/token")]
    [InlineData("open.identityserver.com", Constants.ProtocolRoutePaths.Token, "POST", "https://open.identityserver.com/%63onne%63t/./token")]
    public async Task ValidateProof_WhenHttpHeaderPresent_AndIsValid_ShouldPass_WithThumbprintReturned(string host, string path, string htm, string htu)
    {
        const string method = "POST";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-10);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(htu, htm, signingKey: testKey, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(host: host, path: path, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeFalse();
        actual.Thumbprint.Should().Be(DPoPProofGenerator.Thumprint(testKey));

        var minimumCacheExpiry = fakeNow.Add(fakeOptions.DPoP.ProofTokenValidityDuration + fakeClient.DPoPClockSkew);
        
        Mock.Get(replayCache)
            .Verify(x =>
                x.AddAsync(IdentityServerConstants.ReplayCachePurposes.DPoPJti, testJti, It.Is<DateTimeOffset>(o => o >= minimumCacheExpiry)));
    }
    
    [Theory]
    [InlineData(SecurityAlgorithms.RsaSha256)]
    [InlineData(SecurityAlgorithms.RsaSha384)]
    [InlineData(SecurityAlgorithms.RsaSha512)]
    [InlineData(SecurityAlgorithms.RsaSsaPssSha256)]
    [InlineData(SecurityAlgorithms.RsaSsaPssSha384)]
    [InlineData(SecurityAlgorithms.RsaSsaPssSha512)]
    [InlineData(SecurityAlgorithms.EcdsaSha256)]
    [InlineData(SecurityAlgorithms.EcdsaSha384)]
    [InlineData(SecurityAlgorithms.EcdsaSha512)]
    public async Task ValidateProof_WhenEachSupportedAlgorithmUsed_AndIsValid_ShouldPass_WithThumbprintReturned(string securityAlg)
    {
        const string method = "POST";
        const string htu = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-10);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey(securityAlg);
        var dpopProof = proofGenerator.CreateDPoPProof(htu, method, signingKey: testKey, signingAlg: securityAlg, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(method: method, host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeFalse();
        actual.Thumbprint.Should().Be(DPoPProofGenerator.Thumprint(testKey));
    }
    
    [Theory]
    [InlineData(SecurityAlgorithms.RsaSha384)]
    [InlineData(SecurityAlgorithms.RsaSha512)]
    [InlineData(SecurityAlgorithms.RsaSsaPssSha256)]
    [InlineData(SecurityAlgorithms.RsaSsaPssSha512)]
    [InlineData(SecurityAlgorithms.EcdsaSha256)]
    [InlineData(SecurityAlgorithms.EcdsaSha384)]
    public async Task ValidateProof_WhenUnsupportedAlgorithmUsed_AndIsValid_ShouldFail_WithInvalidDPoPProof(string securityAlg)
    {
        fakeOptions.DPoP.SupportedDPoPSigningAlgorithms = [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.RsaSsaPssSha384, SecurityAlgorithms.EcdsaSha512];
        
        const string method = "POST";
        const string url = "https://open.identityserver.com/" + Constants.ProtocolRoutePaths.Token;

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-10);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey(securityAlg);
        var dpopProof = proofGenerator.CreateDPoPProof(url, method, signingKey: testKey, signingAlg: securityAlg, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(method: method, host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Contain(ValidationConstants.DPoPErrorDescriptions.UnsupportedDPoPSigningAlgorithm);
    }
    
    [Theory]
    [InlineData(SecurityAlgorithms.HmacSha256)]
    [InlineData(SecurityAlgorithms.HmacSha384)]
    [InlineData(SecurityAlgorithms.HmacSha512)]
    public async Task ValidateProof_WhenSymetricAlgorithmUsed_AndIsValid_ShouldFail_WithInvalidDPoPProof(string securityAlg)
    {
        fakeOptions.DPoP.SupportedDPoPSigningAlgorithms = [SecurityAlgorithms.HmacSha256, SecurityAlgorithms.HmacSha384, SecurityAlgorithms.HmacSha512];
        
        const string method = "POST";
        const string htu = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-10);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey(securityAlg);
        var dpopProof = proofGenerator.CreateDPoPProof(htu, method, signingKey: testKey, signingAlg: securityAlg, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(method: method, host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Contain(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHeaderJwkUnsupportedTypeFailed);
    }
    
    [Fact]
    public async Task ValidateProof_WhenBasePathSet_WithHtuExcludesBase_ShouldFail_WithInvalidDPoPProof()
    {
        const string method = "POST";
        const string htu = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-1);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(htu, method, signingKey: testKey, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(method: method, scheme: "https", host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, pathBase: "identity", dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Contain(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHtuClaimInvalid);
    }
    
    [Fact]
    public async Task ValidateProof_WhenBasePathSet_WithHtuExcludesBase_ShouldPass_WithThumbprintReturned()
    {
        const string method = "POST";
        const string htu = $"https://open.identityserver.com/identity/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-1);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(htu, method, signingKey: testKey, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(method: method, scheme: "https", host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, pathBase: "identity", dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeFalse();
        actual.Thumbprint.Should().Be(DPoPProofGenerator.Thumprint(testKey));
    }
    
    [Fact]
    public async Task ValidateProof_WhenOriginalPathRewritten_WithHtuRewrittenPath_ShouldFail_WithInvalidDPoPProof()
    {
        const string method = "POST";
        const string htu = $"https://open.identityserver.com/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-1);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(htu, method, signingKey: testKey, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(method: method, scheme: "https", host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, externalPath: "externpath", dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeTrue();
        actual.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        actual.ErrorDescription.Should().Contain(ValidationConstants.DPoPErrorDescriptions.DPoPProofTokenHtuClaimInvalid);
    }
    
    [Fact]
    public async Task ValidateProof_WhenOriginalPathRewritten_WithHtuUsingOriginalPath_ShouldPass_WithThumbprintReturned()
    {
        const string method = "POST";
        const string htu = $"https://open.identityserver.com/externpath/{Constants.ProtocolRoutePaths.Token}";

        string testJti = Guid.NewGuid().ToString();
        DateTimeOffset testIat = fakeNow.AddSeconds(-1);
        
        var testKey = DPoPProofGenerator.CreateDPoPKey();
        var dpopProof = proofGenerator.CreateDPoPProof(htu, method, signingKey: testKey, iat: testIat, jti: testJti);
        
        SetupClient(requireDpop: true, validationMode: DPoPTokenExpirationValidationMode.Iat);
        SetupHttpRequest(method: method, scheme: "https", host: "open.identityserver.com", path: Constants.ProtocolRoutePaths.Token, externalPath: $"externpath/{Constants.ProtocolRoutePaths.Token}", dpopProof: dpopProof);
        
        var sut = CreateSut();

        var actual = await sut.ValidateProof(fakeClient);
        
        actual.Should().NotBeNull();
        actual.IsError.Should().BeFalse();
        actual.Thumbprint.Should().Be(DPoPProofGenerator.Thumprint(testKey));
    }

    private void SetupClient(bool requireDpop = false, DPoPTokenExpirationValidationMode validationMode = DPoPTokenExpirationValidationMode.Iat, int iatClockSkew = 5)
    {
        fakeClient.RequireDPoP = requireDpop;
        fakeClient.DPoPValidationMode = validationMode;
        fakeClient.DPoPClockSkew = TimeSpan.FromSeconds(iatClockSkew);
    }

    private void SetupHttpRequest(string method = "POST", string scheme = null, string host = null, string pathBase = null, string path = null, string externalPath = null, string query = null, string dpopProof = null)
    {
        fakeContext.Request.Method = method;
        fakeContext.Request.Scheme = scheme ?? "https";
        fakeContext.Request.Host = new HostString(host ?? "https://open.identityserver.com");
        fakeContext.Request.PathBase = new PathString(string.IsNullOrWhiteSpace(pathBase) ? string.Empty : $"/{pathBase}");
        fakeContext.Request.Path = new PathString(string.IsNullOrWhiteSpace(path) ? $"/{Constants.ProtocolRoutePaths.Token}" : $"/{path}");
        fakeContext.Request.QueryString = new QueryString(query ?? string.Empty);
    
        fakeContext.Request.Headers[OidcConstants.HttpHeaders.DPoP] = dpopProof;
        
        if (!string.IsNullOrWhiteSpace(externalPath))
        {
            fakeContext.Items[Constants.EnvironmentKeys.OriginalRequestPath] = new PathString($"/{externalPath}");
        }
    }

    private void ValidateNonceHeaderAdded()
    {
        var expectedNonce = dataProtector.GenerateFakeProtectedData(fakeNow.ToUnixTimeSeconds().ToString());
        
        fakeContext.Response.Headers.Should().ContainKey(OidcConstants.HttpHeaders.DPoPNonce)
            .WhoseValue.Should().Contain(expectedNonce);
    }
}