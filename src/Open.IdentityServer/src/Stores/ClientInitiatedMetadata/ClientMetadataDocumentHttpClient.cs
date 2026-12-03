#nullable enable
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace Open.IdentityServer.Stores;

/// <summary>
/// Loads a client metadata document using HTTP 
/// </summary>
public class ClientMetadataDocumentHttpClient(HttpClient client) : IClientMetadataDocumentClient
{
    /// <summary>
    /// Load the metadata document from the provided URL
    /// </summary>
    /// <param name="metadataUrl">The location of the metadata document</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>the metadata document,and caching recommendations</returns>
    /// <exception cref="ClientMetadataDocumentGetException">thrown when an error occurs loading the document</exception>
    public async Task<GetClientMetadataDocumentResult> GetDocument(Uri metadataUrl, CancellationToken ct = default)
    {
        try
        {
           HttpResponseMessage resp = await client.GetAsync(metadataUrl, ct);
           
           resp.EnsureSuccessStatusCode();
           string document = await resp.Content.ReadAsStringAsync(ct);

           var cacheControl = ParseCacheControl(resp);

           return new GetClientMetadataDocumentResult(document, cacheControl.SuggestedTtl, cacheControl.NoStore);
        }
        catch (HttpRequestException e)
        {
            throw new ClientMetadataDocumentGetException($"Failed to load {metadataUrl} {e.Message}", e);
        }
    }
    
    private static (TimeSpan? SuggestedTtl, bool NoStore) ParseCacheControl(HttpResponseMessage response)
    {
        CacheControlHeaderValue? cc = response.Headers.CacheControl;

        // no-store means do not cache.
        if (cc?.NoStore == true)
        {
            return (null, true);
        }

        // max-age is primary TTL hint.
        if (cc?.MaxAge is TimeSpan maxAge)
        {
            if (maxAge < TimeSpan.Zero) maxAge = TimeSpan.Zero;
            return (maxAge, false);
        }

        return (null, false);
    }
}