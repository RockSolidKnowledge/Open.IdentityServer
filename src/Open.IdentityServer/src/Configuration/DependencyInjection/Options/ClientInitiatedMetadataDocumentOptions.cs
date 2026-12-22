// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;

namespace Open.IdentityServer.Configuration;


/// <summary>
/// Options for Client Initiated Metadata Documents (CIMD)
/// </summary>
public class ClientInitiatedMetadataDocumentOptions
{
    /// <summary>
    /// Caching duration for clients source from a metadata document
    /// Caching duration recommendations from the source will be used
    /// as long as they meet the min,max requirements
    /// </summary>
    /// <param name="Minimum">The lowest value for the cache</param>
    /// <param name="Maximum">The maximum value for the cache</param>
    /// <param name="Default">Default value if no recommendation from the source</param>
    public record CachingOptions(TimeSpan Minimum, TimeSpan Maximum, TimeSpan Default);
        
    /// <summary>
    /// True if it is allowed to have a query argument on the metadata document URL
    /// The current draft RFC says https://datatracker.ietf.org/doc/draft-ietf-oauth-client-id-metadata-document/
    /// states it SHOULD NOT
    /// </summary>
    public bool AllowQueryArguments { get; set; } = false;

    /// <summary>
    /// The caching duration limits, and default cache duration
    /// </summary>
    public CachingOptions Caching { get; set; } = new CachingOptions(
        Minimum:TimeSpan.FromSeconds(30),
        Maximum:TimeSpan.FromMinutes(15),
        Default:TimeSpan.FromSeconds(60));

    /// <summary>
    /// Used to show that CIMD is supported, set to true to make it discoverable
    /// </summary>
    public bool AllowDiscovery { get; set; } = false;

}