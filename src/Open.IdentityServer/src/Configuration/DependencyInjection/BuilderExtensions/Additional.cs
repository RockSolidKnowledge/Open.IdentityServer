// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Modified by Rock Solid Knowledge Ltd. Copyright in modifications 2026, Rock Solid Knowledge Ltd.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.


using Open.IdentityServer.ResponseHandling;
using Open.IdentityServer.Services;
using Open.IdentityServer.Stores;
using Open.IdentityServer.Validation;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System;
using System.Net.Http;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Open.IdentityServer;
using Open.IdentityServer.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Open.IdentityServer.Models;
using Open.IdentityServer.Services.Default;
using Open.IdentityServer.Storage.Services;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Builder extension methods for registering additional services 
/// </summary>
public static class IdentityServerBuilderExtensionsAdditional
{
    /// <summary>
    /// Adds the extension grant validator.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IExtensionGrantValidator"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddExtensionGrantValidator<T>(this IIdentityServerBuilder builder)
        where T : class, IExtensionGrantValidator
    {
        builder.Services.AddTransient<IExtensionGrantValidator, T>();

        return builder;
    }

    /// <summary>
    /// Adds a redirect URI validator.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IRedirectUriValidator"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddRedirectUriValidator<T>(this IIdentityServerBuilder builder)
        where T : class, IRedirectUriValidator
    {
        builder.Services.AddTransient<IRedirectUriValidator, T>();

        return builder;
    }

    /// <summary>
    /// Adds an "AppAuth" (OAuth 2.0 for Native Apps) compliant redirect URI validator (does strict validation but also allows http://127.0.0.1 with random port)
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddAppAuthRedirectUriValidator(this IIdentityServerBuilder builder)
    {
        return builder.AddRedirectUriValidator<StrictRedirectUriValidatorAppAuth>();
    }

    /// <summary>
    /// Adds the resource owner validator.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IResourceOwnerPasswordValidator"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddResourceOwnerValidator<T>(this IIdentityServerBuilder builder)
        where T : class, IResourceOwnerPasswordValidator
    {
        builder.Services.AddTransient<IResourceOwnerPasswordValidator, T>();

        return builder;
    }

    /// <summary>
    /// Adds the profile service.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IProfileService"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddProfileService<T>(this IIdentityServerBuilder builder)
        where T : class, IProfileService
    {
        builder.Services.AddTransient<IProfileService, T>();

        return builder;
    }
        
    /// <summary>
    /// Adds a resource validator.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IResourceValidator"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddResourceValidator<T>(this IIdentityServerBuilder builder)
        where T : class, IResourceValidator
    {
        builder.Services.AddTransient<IResourceValidator, T>();

        return builder;
    }

    /// <summary>
    /// Adds a scope parser.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IScopeParser"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddScopeParser<T>(this IIdentityServerBuilder builder)
        where T : class, IScopeParser
    {
        builder.Services.AddTransient<IScopeParser, T>();

        return builder;
    }

    /// <summary>
    /// Adds a client store.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IClientStore"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddClientStore<T>(this IIdentityServerBuilder builder)
        where T : class, IClientStore
    {
        builder.Services.TryAddTransient(typeof(T));
        builder.Services.AddTransient<IClientStore, ValidatingClientStore<T>>();

        return builder;
    }

    /// <summary>
    /// Adds a resource store.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IResourceStore"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddResourceStore<T>(this IIdentityServerBuilder builder)
        where T : class, IResourceStore
    {
        builder.Services.AddTransient<IResourceStore, T>();

        return builder;
    }

    /// <summary>
    /// Adds a device flow store.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IDeviceFlowStore"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddDeviceFlowStore<T>(this IIdentityServerBuilder builder)
        where T : class, IDeviceFlowStore
    {
        builder.Services.AddTransient<IDeviceFlowStore, T>();

        return builder;
    }

    /// <summary>
    /// Adds a persisted grant store.
    /// </summary>
    /// <typeparam name="T">The type of the concrete grant store that is registered in DI.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddPersistedGrantStore<T>(this IIdentityServerBuilder builder)
        where T : class, IPersistedGrantStore
    {
        builder.Services.AddTransient<IPersistedGrantStore, T>();

        return builder;
    }

    /// <summary>
    /// Adds a CORS policy service.
    /// </summary>
    /// <typeparam name="T">The type of the concrete scope store class that is registered in DI.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddCorsPolicyService<T>(this IIdentityServerBuilder builder)
        where T : class, ICorsPolicyService
    {
        builder.Services.AddTransient<ICorsPolicyService, T>();
        return builder;
    }

    /// <summary>
    /// Adds a CORS policy service cache.
    /// </summary>
    /// <typeparam name="T">The type of the concrete CORS policy service that is registered in DI.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddCorsPolicyCache<T>(this IIdentityServerBuilder builder)
        where T : class, ICorsPolicyService
    {
        builder.Services.TryAddTransient(typeof(T));
        builder.Services.AddTransient<ICorsPolicyService, CachingCorsPolicyService<T>>();
        return builder;
    }

    /// <summary>
    /// Adds the secret parser.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="ISecretParser"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddSecretParser<T>(this IIdentityServerBuilder builder)
        where T : class, ISecretParser
    {
        builder.Services.AddTransient<ISecretParser, T>();

        return builder;
    }

    /// <summary>
    /// Adds the secret validator.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="ISecretValidator"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddSecretValidator<T>(this IIdentityServerBuilder builder)
        where T : class, ISecretValidator
    {
        builder.Services.AddTransient<ISecretValidator, T>();

        return builder;
    }

    /// <summary>
    /// Adds the client store cache.
    /// </summary>
    /// <typeparam name="T">The type of the concrete client store class that is registered in DI.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddClientStoreCache<T>(this IIdentityServerBuilder builder)
        where T : IClientStore
    {
        builder.Services.TryAddTransient(typeof(T));
        builder.Services.AddTransient<ValidatingClientStore<T>>();
        builder.Services.AddTransient<IClientStore, CachingClientStore<ValidatingClientStore<T>>>();

        return builder;
    }

    /// <summary>
    /// Adds the resource store cache.
    /// </summary>
    /// <typeparam name="T">The type of the concrete scope store class that is registered in DI.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddResourceStoreCache<T>(this IIdentityServerBuilder builder)
        where T : IResourceStore
    {
        builder.Services.TryAddTransient(typeof(T));
        builder.Services.AddTransient<IResourceStore, CachingResourceStore<T>>();
        return builder;
    }

    /// <summary>
    /// Adds the authorize interaction response generator.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IAuthorizeInteractionResponseGenerator"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddAuthorizeInteractionResponseGenerator<T>(this IIdentityServerBuilder builder)
        where T : class, IAuthorizeInteractionResponseGenerator
    {
        builder.Services.AddTransient<IAuthorizeInteractionResponseGenerator, T>();

        return builder;
    }

    /// <summary>
    /// Adds the custom authorize request validator.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="ICustomAuthorizeRequestValidator"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddCustomAuthorizeRequestValidator<T>(this IIdentityServerBuilder builder)
        where T : class, ICustomAuthorizeRequestValidator
    {
        builder.Services.AddTransient<ICustomAuthorizeRequestValidator, T>();

        return builder;
    }

    /// <summary>
    /// Adds a custom token request validator.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="ICustomTokenRequestValidator"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddCustomTokenRequestValidator<T>(this IIdentityServerBuilder builder)
        where T : class, ICustomTokenRequestValidator
    {
        builder.Services.AddTransient<ICustomTokenRequestValidator, T>();

        return builder;
    }

    /// <summary>
    /// Adds support for client authentication using JWT bearer assertions.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddJwtBearerClientAuthentication(this IIdentityServerBuilder builder)
    {
        builder.Services.TryAddTransient<IReplayCache, DefaultReplayCache>();
        builder.AddSecretParser<JwtBearerClientAssertionSecretParser>();
        builder.AddSecretValidator<PrivateKeyJwtSecretValidator>();

        return builder;
    }

    /// <summary>
    /// Adds a client configuration validator.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IClientConfigurationValidator"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddClientConfigurationValidator<T>(this IIdentityServerBuilder builder)
        where T : class, IClientConfigurationValidator
    {
        builder.Services.AddTransient<IClientConfigurationValidator, T>();

        return builder;
    }

    /// <summary>
    /// Adds the X509 secret validators for mutual TLS.
    /// </summary>
    /// <remarks>
    /// Client certificates are only accepted as credentials after the certificate authentication scheme
    /// (<c>MutualTls.ClientCertificateAuthenticationScheme</c>, "Certificate" by default)
    /// has authenticated them, on every endpoint that authenticates clients.
    /// The scheme must be registered, usually with <c>services.AddAuthentication().AddCertificate()</c>,
    /// otherwise client authentication with a certificate fails.
    /// The scheme (not the secret validators) performs chain, validity and revocation checks, so configure its
    /// <c>AllowedCertificateTypes</c> and revocation settings appropriately.
    /// </remarks>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddMutualTlsSecretValidators(this IIdentityServerBuilder builder)
    {
        builder.AddSecretParser<MutualTlsSecretParser>();
        builder.AddSecretValidator<X509ThumbprintSecretValidator>();
        builder.AddSecretValidator<X509NameSecretValidator>();

        return builder;
    }

    /// <summary>
    /// Adds a custom back-channel logout service.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IBackChannelLogoutService"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddBackChannelLogoutService<T>(this IIdentityServerBuilder builder)
        where T : class, IBackChannelLogoutService
    {
        builder.Services.AddTransient<IBackChannelLogoutService, T>();

        return builder;
    }

    // todo: check with later previews of ASP.NET Core if this is still required
    /// <summary>
    /// Adds configuration for the HttpClient used for back-channel logout notifications.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="configureClient">The configuration callback.</param>
    /// <returns>The <see cref="IHttpClientBuilder"/> for the named HTTP client, allowing further pipeline configuration.</returns>
    public static IHttpClientBuilder AddBackChannelLogoutHttpClient(this IIdentityServerBuilder builder, Action<HttpClient> configureClient = null)
    {
        const string name = IdentityServerConstants.HttpClients.BackChannelLogoutHttpClient;
        IHttpClientBuilder httpBuilder;

        if (configureClient != null)
        {
            httpBuilder = builder.Services.AddHttpClient(name, configureClient);
        }
        else
        {
            httpBuilder = builder.Services.AddHttpClient(name)
                .ConfigureHttpClient(client => {
                    client.Timeout = TimeSpan.FromSeconds(IdentityServerConstants.HttpClients.DefaultTimeoutSeconds);
                });
        }

        builder.Services.AddTransient<IBackChannelLogoutHttpClient>(s =>
        {
            var httpClientFactory = s.GetRequiredService<IHttpClientFactory>();
            var httpClient = httpClientFactory.CreateClient(name);
            var loggerFactory = s.GetRequiredService<ILoggerFactory>();
            var telemetry = s.GetRequiredService<ITelemetryService>();
                
            return new DefaultBackChannelLogoutHttpClient(httpClient, telemetry, loggerFactory);
        });

        return httpBuilder;
    }


    // todo: check with later previews of ASP.NET Core if this is still required
    /// <summary>
    /// Adds configuration for the HttpClient used for JWT request_uri requests.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="configureClient">The configuration callback.</param>
    /// <returns>The <see cref="IHttpClientBuilder"/> for the named HTTP client, allowing further pipeline configuration.</returns>
    public static IHttpClientBuilder AddJwtRequestUriHttpClient(this IIdentityServerBuilder builder, Action<HttpClient> configureClient = null)
    {
        const string name = IdentityServerConstants.HttpClients.JwtRequestUriHttpClient;
        IHttpClientBuilder httpBuilder;

        if (configureClient != null)
        {
            httpBuilder = builder.Services.AddHttpClient(name, configureClient);
        }
        else
        {
            httpBuilder = builder.Services.AddHttpClient(name)
                .ConfigureHttpClient(client => {
                    client.Timeout = TimeSpan.FromSeconds(IdentityServerConstants.HttpClients.DefaultTimeoutSeconds);
                });
        }
            
        builder.Services.AddTransient<IJwtRequestUriHttpClient, DefaultJwtRequestUriHttpClient>(s =>
        {
            var httpClientFactory = s.GetRequiredService<IHttpClientFactory>();
            var httpClient = httpClientFactory.CreateClient(name);
            var loggerFactory = s.GetRequiredService<ILoggerFactory>();
            var options = s.GetRequiredService<IdentityServerOptions>();
            var telemetry = s.GetRequiredService<ITelemetryService>();

            return new DefaultJwtRequestUriHttpClient(httpClient, options, telemetry, loggerFactory);
        });

        return httpBuilder;
    }

    /// <summary>
    /// Adds a custom authorization request parameter store.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IAuthorizationParametersMessageStore"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddAuthorizationParametersMessageStore<T>(this IIdentityServerBuilder builder)
        where T : class, IAuthorizationParametersMessageStore
    {
        builder.Services.AddTransient<IAuthorizationParametersMessageStore, T>();

        return builder;
    }

    /// <summary>
    /// Adds a custom user session.
    /// </summary>
    /// <typeparam name="T">The concrete <see cref="IUserSession"/> implementation to register.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained.</returns>
    public static IIdentityServerBuilder AddUserSession<T>(this IIdentityServerBuilder builder)
        where T : class, IUserSession
    {
        // This is added as scoped due to the note regarding the AuthenticateAsync
        // method in the Open.IdentityServer.Services.DefaultUserSession implementation.
        builder.Services.AddScoped<IUserSession, T>();

        return builder;
    }

    /// <summary>
    /// Adds server-side session storage to Open.IdentityServer
    /// </summary>
    /// <param name="builder">The builder</param>
    /// <returns>The same <paramref name="builder"/> instance so that additional calls can be chained</returns>
    public static IIdentityServerBuilder AddServerSideSessions(this IIdentityServerBuilder builder)
    {
        builder.Services.AddSingleton<IPostConfigureOptions<CookieAuthenticationOptions>, PostConfigureSessionStoreCookieAuthOptions>();
        builder.Services.TryAddTransient<IServerSessionTicketStore, ServerSessionTicketStore>();
        
        // Token Validators
        builder.Services.AddTransientDecorator<ITokenValidator, DefaultServerSideSessionTokenValidator>();
        builder.Services.AddTransientDecorator<IRefreshTokenService, DefaultServerSideSessionRefreshTokenService>();
        
        // provide default in-memory implementation, not suitable for most production scenarios (following pattern implemented with existing stores)
        builder.Services.TryAddSingleton<IIdentityServerServerSideSessionStore, InMemorySessionStore>();
        
        //Clean-up Service
        builder.Services.AddTransient<ISessionCleanupService, SessionCleanupService>();
        builder.Services.AddSingleton<IHostedService, SessionCleanupHostedService>();
        
        //Add Management Service
        builder.Services.TryAddScoped<ISessionManagementService, DefaultSessionManagementService>();

        return builder;
    }


    /// <summary>
    /// Adds support for client initiated metadata document support
    /// </summary>
    /// <param name="builder">the DI builder</param>
    /// <param name="configureClient">Configure the HttpClient used to obtain the client metadata document</param>
    /// <returns>The DI builder</returns>
    public static IIdentityServerBuilder AddClientInitiatedMetadataDocumentStore(
        this IIdentityServerBuilder builder , Action<HttpClient> configureClient = null )
    {
        configureClient ??= c =>
        {
            c.MaxResponseContentBufferSize = 64 * 1024; // 64 KB
            c.Timeout = TimeSpan.FromSeconds(10);
        };
        
        builder.Services.AddTransient<IClientMetadataReferenceValidator, DefaultClientMetadataReferenceValidator>();
        builder.Services.AddTransient<IClientInitiatedMetadataDocumentLoader, ClientInitiatedMetadataDocumentLoader>();
        builder.Services.AddTransient<IMapClientMetadataDocumentToClient, DefaultClientMetadataMapper>();
        
        builder.Services.AddHttpClient<IClientMetadataDocumentClient,ClientMetadataDocumentHttpClient>(configureClient)
            .ConfigurePrimaryHttpMessageHandler(sp => new HttpClientHandler()
        {
            // Need to prevent fetching documents from non verified URLs
            AllowAutoRedirect = false,
        });

        builder.AddInMemoryCaching();
        
        builder.Services.Decorate<IClientStore, ClientInitiatedMetadataDocumentStore>();

        return builder;
    }

    /// <summary>
    /// Adds a simple client initiated metadata document reference trust validator
    /// </summary>
    /// <param name="builder">The DI builder</param>
    /// <param name="configure">delegate to configure</param>
    /// <returns></returns>
    public static IIdentityServerBuilder AddSimpleClientInitiatedMetadataDocumentReferenceTrustValidator(
        this IIdentityServerBuilder builder , Action<SimpleClientInitiatedMetadataDocumentReferencePathTrustValidatorOptions> configure)
    {
        builder.Services.Configure(configure);
        AddSimpleCIMDReferenceTrustValidator(builder);
        return builder;
    }
    
    /// <summary>
    /// Adds a simple client initiated metadata document reference trust validator
    /// </summary>
    /// <param name="builder">The DI builder</param>
    /// <param name="configure">configuration source</param>
    /// <returns></returns>
    public static IIdentityServerBuilder AddSimpleClientInitiatedMetadataDocumentReferenceTrustValidator(
        this IIdentityServerBuilder builder , IConfiguration configure)
    {
        builder.Services.Configure<SimpleClientInitiatedMetadataDocumentReferencePathTrustValidatorOptions>(configure);
        AddSimpleCIMDReferenceTrustValidator(builder);
        return builder;
    }

    private static void AddSimpleCIMDReferenceTrustValidator(IIdentityServerBuilder builder)
    {
        builder.Services.AddSingleton<IClientMetadataDocumentReferenceTrustValidator, SimpleClientInitiatedMetadataDocumentReferenceTrustValidator>();
    }
}