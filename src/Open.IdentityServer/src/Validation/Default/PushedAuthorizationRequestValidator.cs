// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Open.IdentityServer.Models;
using Open.IdentityServer.Services;

namespace Open.IdentityServer.Validation;

internal class PushedAuthorizationRequestValidator(
    IAuthorizeRequestValidator authorizeRequestValidator,
    IDPoPProofValidator dPoPProofValidator,
    ILogger<PushedAuthorizationRequestValidator> logger) : IPushedAuthorizationRequestValidator
{
    public async Task<PushAuthorizationRequestValidationResult> ValidateAsync(PushedAuthorizationRequestValidationContext validationContext, CancellationToken ct)
    {
        logger.LogDebug("Starting pushed authorization request validation");

        var requestClientId = validationContext.RequestParameters.
            GetValues(OidcConstants.AuthorizeRequest.ClientId)
            ?.SingleOrDefault();
        if (requestClientId != validationContext.PushingClient.ClientId)
        {
            return new PushAuthorizationRequestValidationResult(
                OidcConstants.AuthorizeErrors.InvalidRequest, 
                "client_id does not match the client making the request");
        }
        
        if (validationContext.RequestParameters.GetValues(OidcConstants.AuthorizeRequest.RequestUri) != null)
        {
            return new PushAuthorizationRequestValidationResult(
                OidcConstants.AuthorizeErrors.InvalidRequest,
                $"{OidcConstants.AuthorizeRequest.RequestUri} can only be used at the authorization endpoint");
        }

        AuthorizeRequestValidationResult authorizeRequestValidationResult = await authorizeRequestValidator.ValidateAsync(validationContext.RequestParameters, null);
        
        if (authorizeRequestValidationResult.IsError)
        {
            return new PushAuthorizationRequestValidationResult(authorizeRequestValidationResult.Error, 
                authorizeRequestValidationResult.ErrorDescription);
        }
        
        DPoPProofValidationResult dPoPProofValidationResult = await dPoPProofValidator.ValidateProof(authorizeRequestValidationResult.ValidatedRequest.Client);

        if (dPoPProofValidationResult.IsValid())
        {
            if (!string.IsNullOrWhiteSpace(dPoPProofValidationResult.Thumbprint))
            {
                string jktParam = validationContext.RequestParameters.GetValues(OidcConstants.AuthorizeRequest.DPoPKeyThumbprint)?.SingleOrDefault();
                
                if (!string.IsNullOrWhiteSpace(jktParam) &&
                    !jktParam.Equals(dPoPProofValidationResult.Thumbprint, StringComparison.Ordinal))
                {
                    return new PushAuthorizationRequestValidationResult(OidcConstants.TokenErrors.InvalidDPoPProof, OidcConstants.AuthorizeErrorDescriptions.DPoPProofAndJktMismatch);
                }

                authorizeRequestValidationResult.ValidatedRequest.Raw[OidcConstants.AuthorizeRequest.DPoPKeyThumbprint] = dPoPProofValidationResult.Thumbprint;
            }
        }
        else
        {
            return new PushAuthorizationRequestValidationResult(dPoPProofValidationResult.ValidationError!, 
                dPoPProofValidationResult.ValidationErrorDescription ?? string.Empty);
        }
        
        logger.LogTrace("Pushed authorization request validation completed. Success.");
        
        return new PushAuthorizationRequestValidationResult(authorizeRequestValidationResult.ValidatedRequest);
    }
}