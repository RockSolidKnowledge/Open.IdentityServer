using System;
using System.Collections.Specialized;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using Open.IdentityServer;
using Open.IdentityServer.Models;
using Open.IdentityServer.Validation;
using Xunit;

#nullable enable

namespace IdentityServer.UnitTests.Validation;

public class PushedAuthorizationRequestValidatorTests
{
    private readonly Mock<IAuthorizeRequestValidator> authorizeRequestValidator = new();
    private readonly Mock<IDPoPProofValidator> dPoPProofValidator = new();
    private readonly Mock<ILogger<PushedAuthorizationRequestValidator>> logger = new();
    
    private readonly Client callingClient;
    private readonly PushedAuthorizationRequestValidationContext validPushAuthorizationRequestValidationContext;

    public PushedAuthorizationRequestValidatorTests()
    {
        callingClient = new Client
        {
            ClientId = "client",
            ClientName = "Client",
        };
        validPushAuthorizationRequestValidationContext = new PushedAuthorizationRequestValidationContext(new NameValueCollection(){ { "client_id", "client" } }, callingClient);
        
        dPoPProofValidator.Setup(x => x.ValidateProof(It.IsAny<Client>()))
            .ReturnsAsync(DPoPProofValidationResult.NotPresent());
    }

    [Fact]
    public async Task ValidateAsync_when_called_with_request_that_contains_request_uri_should_respond_with_error()
    {
        var sut = CreateSut();

        var parameters =new NameValueCollection()
        {
            { "client_id", "client" },
            { "request_uri", "urn:somethingRandom" }
        };
        
        PushAuthorizationRequestValidationResult result = await sut.ValidateAsync(new PushedAuthorizationRequestValidationContext(parameters, callingClient),CancellationToken.None);
        
        result.IsError.Should().BeTrue();
        result.Error.Should().Be(OidcConstants.AuthorizeErrors.InvalidRequest);
        result.ErrorDescription.Should().Be("request_uri can only be used at the authorization endpoint");
    }

    [Fact]
    public async Task ValidateAsync_when_called_with_request_should_call_authorize_endpoint_validator()
    {
        var sut = CreateSut();
        var parameters = new NameValueCollection
        {
            { "client_id", "client" }
        };
        
        StubAuthorizeRequestValidatorSuccess(parameters);
        
        PushAuthorizationRequestValidationResult result = await sut
            .ValidateAsync(new PushedAuthorizationRequestValidationContext(parameters, callingClient),CancellationToken.None);

        authorizeRequestValidator.Verify(arv=>arv.ValidateAsync(
                It.Is<AuthorizeRequestValidationContext>(c => c.Parameters == parameters && c.Subject == null)),Times.Once);
    }

    private void StubAuthorizeRequestValidatorSuccess(NameValueCollection? parameters = null)
    {
        authorizeRequestValidator.Setup(arv => arv.ValidateAsync(
                It.Is<AuthorizeRequestValidationContext>(c =>
                    c.Parameters == (parameters ?? new NameValueCollection()) && c.Subject == null)))
            .ReturnsAsync(new AuthorizeRequestValidationResult(new ValidatedAuthorizeRequest
            {
                Client = new Client(),
                Raw = new NameValueCollection(),
            }));
    }

    [Fact]
    public async Task ValidateAsync_when_called_with_valid_request_should_return_good_validation_result()
    {
        var sut = CreateSut();
        var parameters = new NameValueCollection()
        {
            { "client_id", "client" }
        };
        var expectedValidatedAuthorizeRequest = new ValidatedAuthorizeRequest();
        
        authorizeRequestValidator.Setup(arv=>arv.ValidateAsync(
                It.Is<AuthorizeRequestValidationContext>(c => c.Parameters == parameters && c.Subject == null)))
            .ReturnsAsync(new AuthorizeRequestValidationResult(expectedValidatedAuthorizeRequest));
        
        PushAuthorizationRequestValidationResult result = await sut
            .ValidateAsync(new PushedAuthorizationRequestValidationContext(parameters, callingClient),CancellationToken.None);

      result.ValidatedAuthorizeRequest.Should().Be(expectedValidatedAuthorizeRequest);
      result.IsError.Should().BeFalse();
    }
    
    [Fact]
    public async Task ValidateAsync_when_called_with_invalid_request_should_return_validation_result_with_error()
    {
        var sut = CreateSut();
        var parameters = new NameValueCollection()
        {
            { "client_id", "client" }
        };
        var expectedValidatedAuthorizeRequest = new ValidatedAuthorizeRequest();
        var expectedError = "authorize validation failed";
        var expectedErrorDescription = "authorize validation failed description";
        
        authorizeRequestValidator.Setup(arv=>arv.ValidateAsync(
                It.Is<AuthorizeRequestValidationContext>(c => c.Parameters == parameters && c.Subject == null)))
            .ReturnsAsync(new AuthorizeRequestValidationResult(expectedValidatedAuthorizeRequest,expectedError,expectedErrorDescription));
        
        PushAuthorizationRequestValidationResult result = await sut
            .ValidateAsync(new PushedAuthorizationRequestValidationContext(parameters, callingClient),
                           CancellationToken.None);
        
        result.IsError.Should().BeTrue();
        result.Error.Should().Be(expectedError);
        result.ErrorDescription.Should().Be(expectedErrorDescription);
    }
    
    [Fact]
    public async Task ValidateAsync_when_called_should_log_starting_and_completing_validation()
    {
        var sut = CreateSut();

        StubAuthorizeRequestValidatorSuccess(validPushAuthorizationRequestValidationContext.RequestParameters);
        
        PushAuthorizationRequestValidationResult result = await sut.ValidateAsync(validPushAuthorizationRequestValidationContext, CancellationToken.None);
        
        VerifyLog(LogLevel.Debug,"Starting pushed authorization request validation");
        VerifyLog(LogLevel.Trace,"Pushed authorization request validation completed. Success.");
    }

    [Fact]
    public async Task ValidateAsync_when_called_with_request_for_another_client_should_be_invalid()
    {
        var sut = CreateSut();
        var parameters = new NameValueCollection()
        {
            { "client_id", "different-client" },
        };
        var expectedError = OidcConstants.AuthorizeErrors.InvalidRequest;
        
        PushAuthorizationRequestValidationResult result = await sut
            .ValidateAsync(new PushedAuthorizationRequestValidationContext(parameters, callingClient),
                CancellationToken.None);
        
        result.IsError.Should().BeTrue();
        result.Error.Should().Be(expectedError);
    }

    [Fact]
    public async Task ValidateAsync_when_called_with_dpop_poof_header_and_is_invalid_should_return_invalid_result()
    {
        var sut = CreateSut();
        var parameters = new NameValueCollection()
        {
            { "client_id", "client" }
        };
        var expectedValidatedAuthorizeRequest = new ValidatedAuthorizeRequest
        {
            Client = new Client { ClientId = "client" },
            Raw = new NameValueCollection(),
        };

        var dpopValidationResult = DPoPProofValidationResult.Invalid();
        dPoPProofValidator.Setup(x => x.ValidateProof(expectedValidatedAuthorizeRequest.Client))
            .ReturnsAsync(dpopValidationResult);
        
        authorizeRequestValidator.Setup(arv=>arv.ValidateAsync(
                It.Is<AuthorizeRequestValidationContext>(c =>
                    c.Parameters == parameters && c.Subject == null)))
            .ReturnsAsync(new AuthorizeRequestValidationResult(expectedValidatedAuthorizeRequest));
        
        PushAuthorizationRequestValidationResult result = await sut
            .ValidateAsync(new PushedAuthorizationRequestValidationContext(parameters, callingClient),CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.Error.Should().Be(dpopValidationResult.Error);
    }

    [Fact]
    public async Task ValidateAsync_when_called_with_dpop_poof_header_and_is_valid_should_return_good_validation_result_with_jkt_set_in_raw()
    {
        var sut = CreateSut();
        var parameters = new NameValueCollection()
        {
            { "client_id", "client" }
        };
        var expectedValidatedAuthorizeRequest = new ValidatedAuthorizeRequest
        {
            Client = new Client { ClientId = "client" },
            Raw = new NameValueCollection(),
        };

        var dpopValidationResult = DPoPProofValidationResult.Valid("fake-thumbprint");
        dPoPProofValidator.Setup(x => x.ValidateProof(expectedValidatedAuthorizeRequest.Client))
            .ReturnsAsync(dpopValidationResult);
        
        authorizeRequestValidator.Setup(arv=>arv.ValidateAsync(
                It.Is<AuthorizeRequestValidationContext>(c =>
                    c.Parameters == parameters && c.Subject == null)))
            .ReturnsAsync(new AuthorizeRequestValidationResult(expectedValidatedAuthorizeRequest));
        
        PushAuthorizationRequestValidationResult result = await sut
            .ValidateAsync(new PushedAuthorizationRequestValidationContext(parameters, callingClient),CancellationToken.None);
        
        result.ValidatedAuthorizeRequest.Raw[OidcConstants.AuthorizeRequest.DPoPKeyThumbprint].Should().Be("fake-thumbprint");
        result.IsError.Should().BeFalse();
    }

    [Fact]
    public async Task ValidateAsync_when_called_with_dpop_poof_thumbprint_should_return_good_validation_result()
    {
        var sut = CreateSut();
        var parameters = new NameValueCollection()
        {
            { "client_id", "client" },
            { OidcConstants.AuthorizeRequest.DPoPKeyThumbprint, "fake-thumbprint" },
        };
        var expectedValidatedAuthorizeRequest = new ValidatedAuthorizeRequest
        {
            Client = new Client { ClientId = "client" },
            Raw = new NameValueCollection(),
        };

        dPoPProofValidator.Setup(x => x.ValidateProof(expectedValidatedAuthorizeRequest.Client))
            .ReturnsAsync(DPoPProofValidationResult.NotPresent);
        
        authorizeRequestValidator.Setup(arv=>arv.ValidateAsync(
                It.Is<AuthorizeRequestValidationContext>(c =>
                    c.Parameters == parameters && c.Subject == null)))
            .ReturnsAsync(new AuthorizeRequestValidationResult(expectedValidatedAuthorizeRequest));
        
        PushAuthorizationRequestValidationResult result = await sut
            .ValidateAsync(new PushedAuthorizationRequestValidationContext(parameters, callingClient),CancellationToken.None);

        result.IsError.Should().BeFalse();
    }

    [Fact]
    public async Task ValidateAsync_when_called_with_dpop_poof_header_and_dpop_poof_thumbprint_and_thumbprints_match_should_return_good_validation_result_with_jkt_set_in_raw()
    {
        var sut = CreateSut();
        var parameters = new NameValueCollection()
        {
            { "client_id", "client" },
            { OidcConstants.AuthorizeRequest.DPoPKeyThumbprint, "fake-thumbprint" },
        };
        var expectedValidatedAuthorizeRequest = new ValidatedAuthorizeRequest
        {
            Client = new Client { ClientId = "client" },
            Raw = new NameValueCollection(),
        };

        var dpopValidationResult = DPoPProofValidationResult.Valid("fake-thumbprint");
        dPoPProofValidator.Setup(x => x.ValidateProof(expectedValidatedAuthorizeRequest.Client))
            .ReturnsAsync(dpopValidationResult);
        
        authorizeRequestValidator.Setup(arv=>arv.ValidateAsync(
                It.Is<AuthorizeRequestValidationContext>(c =>
                    c.Parameters == parameters && c.Subject == null)))
            .ReturnsAsync(new AuthorizeRequestValidationResult(expectedValidatedAuthorizeRequest));
        
        PushAuthorizationRequestValidationResult result = await sut
            .ValidateAsync(new PushedAuthorizationRequestValidationContext(parameters, callingClient),CancellationToken.None);

        result.ValidatedAuthorizeRequest.Raw[OidcConstants.AuthorizeRequest.DPoPKeyThumbprint].Should().Be("fake-thumbprint");
        result.IsError.Should().BeFalse();
    }

    [Fact]
    public async Task ValidateAsync_when_called_with_dpop_poof_header_and_dpop_poof_thumbprint_and_thumbprints_dont_match_should_return_dpop_invalid_result()
    {
        var sut = CreateSut();
        var parameters = new NameValueCollection()
        {
            { "client_id", "client" },
            { OidcConstants.AuthorizeRequest.DPoPKeyThumbprint, "fake-thumbprint" },
        };
        var expectedValidatedAuthorizeRequest = new ValidatedAuthorizeRequest
        {
            Client = new Client { ClientId = "client" },
            Raw = new NameValueCollection(),
        };

        var dpopValidationResult = DPoPProofValidationResult.Valid("other-fake-thumbprint");
        dPoPProofValidator.Setup(x => x.ValidateProof(expectedValidatedAuthorizeRequest.Client))
            .ReturnsAsync(dpopValidationResult);
        
        authorizeRequestValidator.Setup(arv=>arv.ValidateAsync(
                It.Is<AuthorizeRequestValidationContext>(c =>
                    c.Parameters == parameters && c.Subject == null)))
            .ReturnsAsync(new AuthorizeRequestValidationResult(expectedValidatedAuthorizeRequest));
        
        PushAuthorizationRequestValidationResult result = await sut
            .ValidateAsync(new PushedAuthorizationRequestValidationContext(parameters, callingClient),CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.Error.Should().Be(OidcConstants.TokenErrors.InvalidDPoPProof);
        result.ErrorDescription.Should().Be(OidcConstants.AuthorizeErrorDescriptions.DPoPProofAndJktMismatch);
    }
    
    private void VerifyLog(LogLevel logLevel, string expectedMessage)
    {
        logger.Verify(x => x.Log(
                logLevel,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((value, _) =>
                    value.ToString() != null &&
                    value.ToString()!.Contains(expectedMessage)),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
    
    private PushedAuthorizationRequestValidator CreateSut()
    {
        return new PushedAuthorizationRequestValidator(authorizeRequestValidator.Object, dPoPProofValidator.Object, logger.Object);
    }
}