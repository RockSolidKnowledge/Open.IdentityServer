#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Open.IdentityServer.Stores;

#nullable enable
/// <summary>
/// The result of fetching the document
/// </summary>
/// <param name="Document">the metadata document</param>
/// <param name="TimeToLive">If present recommended cache lifetime from the document source</param>
/// <param name="NoCache">Don't cache, recommendation from the document source</param>
public record GetClientMetadataDocumentResult(string Document ,  TimeSpan? TimeToLive ,bool NoCache)
{
    
}
/// <summary>
/// Client abstraction for loading the metadata document
/// </summary>
public interface IClientMetadataDocumentClient
{
    /// <summary>
    /// Load the metadata document found at the supplied url
    /// </summary>
    /// <param name="metadataUrl">The URL to the metadata</param>
    /// <param name="ct">Cancellation Token</param>
    /// <returns>the document text, and cache recommendations</returns>
    /// <exception cref="ClientMetadataDocumentGetException">Thrown when failed to load the document</exception>
    Task<GetClientMetadataDocumentResult> GetDocument(Uri metadataUrl, CancellationToken ct = default);
}