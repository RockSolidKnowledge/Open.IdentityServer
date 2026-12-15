#nullable enable
using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Open.IdentityServer.Configuration;
using Open.IdentityServer.Models;
using Open.IdentityServer.Storage.Models;
using Open.IdentityServer.Storage.Services;

namespace Open.IdentityServer.Stores;

/// <summary>
/// Loads and maps a client metadata document
/// </summary>
/// <param name="mapper">The mapper to convert the document to a client</param>
/// <param name="documentClient">Client used to obtain the document</param>
/// <param name="cache">The in memory cache used to cache the CIMD client</param>
/// <param name="options">Options used to configure the behaviour</param>
/// <param name="logger">logs any issues</param>
public class ClientInitiatedMetadataDocumentLoader(
    IMapClientMetadataDocumentToClient mapper,
    IClientMetadataDocumentClient documentClient,
    IMemoryCache cache,
    IdentityServerOptions options,
    ILogger<ClientInitiatedMetadataDocumentLoader> logger
    ) : IClientInitiatedMetadataDocumentLoader
{
    /// <summary>
    /// Loads a client configuration from a client initiated metadata reference
    /// </summary>
    /// <param name="clientReference">the uri to the client metadata document</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>Returns the loaded client or null if failed</returns>
    public async ValueTask<Client?> Load(Uri clientReference , CancellationToken ct = default)
    {
        try
        {
            logger.LogInformation("Attempting to load {clientReference}",clientReference);
            return await LoadClient(clientReference, ct);
        }
        catch (ClientMetadataDocumentGetException e)
        {
            logger.LogError(e,"Failed to load client metadata document from {clientReference}",clientReference);
            return null;
        }
        catch (JsonException e)
        {
            logger.LogError(e,"Failed to deserialize client metadata document from {clientReference}",clientReference);
            return null;
        }
    }

    // These members specifically made public to allow for easier testing
    /// <summary>
    /// Contains the dictionary of inflight Client lookups, this is used
    /// to ensure only 1 inflight request is ever occurring for a given URI
    /// </summary>
    public readonly ConcurrentDictionary<Uri, Lazy<Task<Client?>>> Loaders = new();

    /// <summary>
    /// Creates the key used to cache a CIMD client
    /// </summary>
    /// <param name="clientReference">URI to the metadata document</param>
    /// <returns>the cache key</returns>
    public string CreateCacheKey(Uri clientReference) => $"cimd:{clientReference}";
    
    private async Task<Client?> LoadClient(Uri clientReference, CancellationToken ct)
    {
     return await Loaders.GetOrAdd(clientReference,  cr => new Lazy<Task<Client?>>(async () => 
        {
            try
            {
                string cacheKey = CreateCacheKey(cr);
                if(cache.TryGetValue( cacheKey,out Client? cachedClient))
                {
                    return cachedClient;
                }
        
                return await LoadAndCache(cr,cacheKey, ct);
            }
            finally
            {
                 Loaders.TryRemove(cr, out _);
            }
        })).Value;
    }

    private async Task<Client?> LoadAndCache(Uri clientReference, string cacheKey , CancellationToken ct)
    {
        GetClientMetadataDocumentResult getDocumentResult = await documentClient
            .GetDocument(clientReference, ct);

        ClientMetadataDocument? document = JsonSerializer
            .Deserialize<ClientMetadataDocument>(getDocumentResult.Document);

        if (document == null)
        {
            return null;
        }

        Client client = mapper.Map(document);

        if (getDocumentResult.NoCache)
        {
            return client;
        }
        
        TimeSpan ttl = CalculateCacheDuration(getDocumentResult);

        using ICacheEntry entry = cache.CreateEntry(cacheKey);
        entry.Value = client;
        entry.AbsoluteExpirationRelativeToNow = ttl;

        return client;
    }

    private TimeSpan CalculateCacheDuration(GetClientMetadataDocumentResult getDocumentResult)
    {
        TimeSpan ttl = options.ClientInitiatedMetadataDocuments.Caching.Default;
        if (getDocumentResult.TimeToLive != null)
        {
            ttl = getDocumentResult.TimeToLive.Value;
            if (ttl < options.ClientInitiatedMetadataDocuments.Caching.Minimum)
            {
                ttl = options.ClientInitiatedMetadataDocuments.Caching.Minimum;
            }
            
            if (ttl > options.ClientInitiatedMetadataDocuments.Caching.Maximum)
            {
                ttl = options.ClientInitiatedMetadataDocuments.Caching.Maximum;
            }
        }

        return ttl;
    }
}