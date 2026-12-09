// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Modified by Rock Solid Knowledge Ltd. Copyright in modifications 2026, Rock Solid Knowledge Ltd.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.


using Open.IdentityServer.Extensions;
using Open.IdentityServer.Models;
using Open.IdentityServer.Services;
using Open.IdentityServer.Stores;
using Open.IdentityServer.Validation;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading.Tasks;
using Open.IdentityServer.Configuration;

namespace Open.IdentityServer.ResponseHandling;

/// <summary>
/// The authorize response generator
/// </summary>
/// <seealso cref="Open.IdentityServer.ResponseHandling.IAuthorizeResponseGenerator" />
public class AuthorizeResponseGenerator : IAuthorizeResponseGenerator
{
    /// <summary>
    /// The token service
    /// </summary>
    protected readonly ITokenService TokenService;

    /// <summary>
    /// The authorization code store
    /// </summary>
    protected readonly IAuthorizationCodeStore AuthorizationCodeStore;

    /// <summary>
    /// The event service
    /// </summary>
    protected readonly IEventService Events;

    /// <summary>
    /// The logger
    /// </summary>
    protected readonly ILogger Logger;

    /// <summary>
    /// The clock
    /// </summary>
    protected readonly TimeProvider Clock;

    /// <summary>
    /// The key material service
    /// </summary>
    protected readonly IKeyMaterialService KeyMaterialService;
    
    /// <summary>
    /// The telemetry service
    /// </summary>
    protected readonly ITelemetryService TelemetryService;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuthorizeResponseGenerator"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="tokenService">The token service.</param>
    /// <param name="keyMaterialService">The key material service used to retrieve signing credentials.</param>
    /// <param name="authorizationCodeStore">The authorization code store.</param>
    /// <param name="events">The events.</param>
    /// <param name="telemetry">The telemetry service</param>
    public AuthorizeResponseGenerator(
        TimeProvider clock,
        ITokenService tokenService,
        IKeyMaterialService keyMaterialService,
        IAuthorizationCodeStore authorizationCodeStore,
        ILogger<AuthorizeResponseGenerator> logger,
        IEventService events,
        ITelemetryService telemetry)
    {
        Clock = clock;
        TokenService = tokenService;
        KeyMaterialService = keyMaterialService;
        AuthorizationCodeStore = authorizationCodeStore;
        Events = events;
        Logger = logger;
        TelemetryService = telemetry;
    }

    /// <summary>
    /// Creates the response
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>An <see cref="AuthorizeResponse"/> generated for the appropriate grant type (code, implicit, or hybrid).</returns>
    /// <exception cref="System.InvalidOperationException">invalid grant type: " + request.GrantType</exception>
    public virtual async Task<AuthorizeResponse> CreateResponseAsync(ValidatedAuthorizeRequest request)
    {
        using var trace = TelemetryService.Trace(TelemetryConstants.TraceCategories.Basic, this);
        trace
            ?.AddTag(TelemetryConstants.TagConstants.Client, request.Client.ClientId)
            ?.AddTag(TelemetryConstants.TagConstants.GrantType, request.GrantType);
        
        // Only a client that lists no algorithm, or lists ML-DSA, can get an ML-DSA key; for any other client the key
        // is not looked up here, so a host whose token service signs elsewhere sees no new lookup.
        if (request.ResponseType is OidcConstants.ResponseTypes.IdTokenToken or OidcConstants.ResponseTypes.CodeIdToken or OidcConstants.ResponseTypes.CodeIdTokenToken)
        {
            var identityTokenAlgorithms = request.Client.AllowedIdentityTokenSigningAlgorithms;
            if (identityTokenAlgorithms.IsNullOrEmpty() || identityTokenAlgorithms.Any(CryptoHelper.IsMlDsaAlgorithm))
            {
                // Refuse before anything is stored: these identity tokens require at_hash or c_hash, and no hash function is standardized for ML-DSA.
                var credential = await KeyMaterialService.GetSigningCredentialsAsync(identityTokenAlgorithms);
                if (credential?.Algorithm.IsMlDsaAlgorithm() == true)
                {
                    Logger.LogError(
                        "Cannot return an id_token signed with {Algorithm} for response_type {ResponseType}: it requires at_hash or c_hash, and no hash function is standardized for ML-DSA. List a non-ML-DSA algorithm in AllowedIdentityTokenSigningAlgorithms for client {ClientId}, or register a non-ML-DSA key first.",
                        credential.Algorithm, 
                        request.ResponseType, 
                        request.Client.ClientId
                    );
                
                    return new AuthorizeResponse
                    {
                        Request = request,
                        Error = OidcConstants.AuthorizeErrors.ServerError,
                        ErrorDescription = "The identity token for this request cannot be signed."
                    };
                }
            }
        }

        if (request.GrantType == GrantType.AuthorizationCode)
        {
            return await CreateCodeFlowResponseAsync(request);
        }

        if (request.GrantType == GrantType.Implicit)
        {
            return await CreateImplicitFlowResponseAsync(request);
        }

        if (request.GrantType == GrantType.Hybrid)
        {
            return await CreateHybridFlowResponseAsync(request);
        }

        Logger.LogError("Unsupported grant type: " + request.GrantType);
        throw new InvalidOperationException("invalid grant type: " + request.GrantType);
    }

    /// <summary>
    /// Creates the response for a hybrid flow request
    /// </summary>
    /// <param name="request">The validated authorize request for the hybrid flow.</param>
    /// <returns>An <see cref="AuthorizeResponse"/> containing both an authorization code and the implicit flow tokens.</returns>
    protected virtual async Task<AuthorizeResponse> CreateHybridFlowResponseAsync(ValidatedAuthorizeRequest request)
    {
        Logger.LogDebug("Creating Hybrid Flow response.");

        var code = await CreateCodeAsync(request);
        var id = await AuthorizationCodeStore.StoreAuthorizationCodeAsync(code);

        var response = await CreateImplicitFlowResponseAsync(request, id);
        response.Code = id;

        return response;
    }

    /// <summary>
    /// Creates the response for a code flow request
    /// </summary>
    /// <param name="request">The validated authorize request for the authorization code flow.</param>
    /// <returns>An <see cref="AuthorizeResponse"/> containing the authorization code.</returns>
    protected virtual async Task<AuthorizeResponse> CreateCodeFlowResponseAsync(ValidatedAuthorizeRequest request)
    {
        Logger.LogDebug("Creating Authorization Code Flow response.");

        var code = await CreateCodeAsync(request);
        var id = await AuthorizationCodeStore.StoreAuthorizationCodeAsync(code);

        var response = new AuthorizeResponse
        {
            Request = request,
            Code = id,
            SessionState = request.GenerateSessionStateValue()
        };

        return response;
    }

    /// <summary>
    /// Creates the response for an implicit flow request
    /// </summary>
    /// <param name="request">The validated authorize request for the implicit flow.</param>
    /// <param name="authorizationCode">An optional authorization code to hash into the identity token's <c>c_hash</c> claim; supplied when called from the hybrid flow.</param>
    /// <returns>An <see cref="AuthorizeResponse"/> containing any requested access token and/or identity token.</returns>
    protected virtual async Task<AuthorizeResponse> CreateImplicitFlowResponseAsync(ValidatedAuthorizeRequest request, string authorizationCode = null)
    {
        Logger.LogDebug("Creating Implicit Flow response.");

        string accessTokenValue = null;
        int accessTokenLifetime = 0;

        var responseTypes = request.ResponseType.FromSpaceSeparatedString();

        if (responseTypes.Contains(OidcConstants.ResponseTypes.Token))
        {
            request.ValidatedResources.DownscopeWhenResourceIndicators(request);
            
            var tokenRequest = new TokenCreationRequest
            {
                Subject = request.Subject,
                ValidatedResources = request.ValidatedResources,
                ValidatedRequest = request,
                ResourceIndicatorsUsed = request.RequestedResourceIndicators.Count != 0,
            };

            var accessToken = await TokenService.CreateAccessTokenAsync(tokenRequest);
            accessTokenLifetime = accessToken.Lifetime;

            accessTokenValue = await TokenService.CreateSecurityTokenAsync(accessToken);
        }

        string jwt = null;
        if (responseTypes.Contains(OidcConstants.ResponseTypes.IdToken))
        {
            string stateHash = null;
            if (request.State.IsPresent())
            {
                var credential = await KeyMaterialService.GetSigningCredentialsAsync(request.Client.AllowedIdentityTokenSigningAlgorithms);
                if (credential == null)
                {
                    throw new InvalidOperationException("No signing credential is configured.");
                }

                var algorithm = credential.Algorithm;
                stateHash = algorithm.IsMlDsaAlgorithm() ? null : CryptoHelper.CreateHashClaimValue(request.State, algorithm);
            }

            var tokenRequest = new TokenCreationRequest
            {
                ValidatedRequest = request,
                Subject = request.Subject,
                ValidatedResources = request.ValidatedResources,
                Nonce = request.Raw.Get(OidcConstants.AuthorizeRequest.Nonce),
                IncludeAllIdentityClaims = !request.AccessTokenRequested,
                AccessTokenToHash = accessTokenValue,
                AuthorizationCodeToHash = authorizationCode,
                StateHash = stateHash,
            };

            var idToken = await TokenService.CreateIdentityTokenAsync(tokenRequest);
            jwt = await TokenService.CreateSecurityTokenAsync(idToken);
        }

        var response = new AuthorizeResponse
        {
            Request = request,
            AccessToken = accessTokenValue,
            AccessTokenLifetime = accessTokenLifetime,
            IdentityToken = jwt,
            SessionState = request.GenerateSessionStateValue()
        };

        return response;
    }

    /// <summary>
    /// Creates an authorization code
    /// </summary>
    /// <param name="request">The validated authorize request from which to build the authorization code.</param>
    /// <returns>A fully populated <see cref="AuthorizationCode"/> ready to be stored.</returns>
    protected virtual async Task<AuthorizationCode> CreateCodeAsync(ValidatedAuthorizeRequest request)
    {
        string stateHash = null;
        if (request.State.IsPresent())
        {
            var credential = await KeyMaterialService.GetSigningCredentialsAsync(request.Client.AllowedIdentityTokenSigningAlgorithms);
            if (credential == null)
            {
                throw new InvalidOperationException("No signing credential is configured.");
            }

            var algorithm = credential.Algorithm;
            stateHash = algorithm.IsMlDsaAlgorithm() ?
                null :
                CryptoHelper.CreateHashClaimValue(request.State, algorithm);
        }

        var code = new AuthorizationCode
        {
            CreationTime = Clock.GetUtcNow().UtcDateTime,
            ClientId = request.Client.ClientId,
            Lifetime = request.Client.AuthorizationCodeLifetime,
            Subject = request.Subject,
            SessionId = request.SessionId,
            Description = request.Description,
            CodeChallenge = request.CodeChallenge.Sha256(),
            CodeChallengeMethod = request.CodeChallengeMethod,

            IsOpenId = request.IsOpenIdRequest,
            RequestedScopes = request.ValidatedResources.RawScopeValues,
            RedirectUri = request.RedirectUri,
            Nonce = request.Nonce,
            StateHash = stateHash,

            WasConsentShown = request.WasConsentShown,

            RequestedResourceIndicators = request.RequestedResourceIndicators,
        };

        return code;
    }
}