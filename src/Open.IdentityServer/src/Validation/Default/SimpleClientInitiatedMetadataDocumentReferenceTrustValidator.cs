// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace Open.IdentityServer.Validation;

/// <summary>
///
/// </summary>
public enum PermitWhen {
    /// <summary>
    /// The trust validator will return true if the URI matches no patterns
    /// </summary>
    NotMatched ,

    /// <summary>
    /// The trust validator will return true if the URI matches at least one pattern
    /// </summary>
    Matched };

/// <summary>
/// The options used to configure the PatternMatchingClientMetadataReferenceTrustValidator
/// </summary>
public class SimpleClientInitiatedMetadataDocumentReferencePathTrustValidatorOptions
{
    /// <summary>
    /// Determines the trust decision based on if the URI matches one of the patterns
    /// </summary>
    public PermitWhen Permit { get; set; } = PermitWhen.Matched;

    /// <summary>
    /// The list of URIs to match against
    /// </summary>
    public string[] MatchingUris { get; set; } = [];
}

/// <summary>
/// Used by a CIMD to determine if the URL being used to load client metadata is allowed. Configured with a set of
/// possible URLs, pattern URLs that end with a / will allow any URL that starts with that path
/// No wildcards are allowed, and the URL must match exactly.
/// </summary>
public class SimpleClientInitiatedMetadataDocumentReferenceTrustValidator : IClientMetadataDocumentReferenceTrustValidator
{
    private readonly PermitWhen permit;
    private readonly Uri[] toMatch;

    /// <summary>
    /// Initialise with the set of options for validating URLs
    /// </summary>
    /// <param name="options">Options used to configure the policy</param>
    public SimpleClientInitiatedMetadataDocumentReferenceTrustValidator(IOptions<SimpleClientInitiatedMetadataDocumentReferencePathTrustValidatorOptions> options)
    {
        permit = options.Value.Permit;
        toMatch = options.Value
            .MatchingUris
            .Select(ToValidPatternUri)
            .ToArray();
    }

    /// <summary>
    /// Validate if a URI being used to load client metadata should be trusted
    /// </summary>
    /// <param name="reference">The URI to be checked</param>
    /// <returns>true if the URI can be trusted</returns>
    public ValueTask<bool> IsTrusted(Uri reference)
    {
        bool matched = toMatch.Any(m => Match(m, reference));

        return new ValueTask<bool>(permit == PermitWhen.Matched ? matched : !matched);
    }
    
    private static Uri ToValidPatternUri(string patternAsString)
    {
        if (Uri.TryCreate(patternAsString, UriKind.Absolute, out Uri pattern) == false)
        {
            throw new ArgumentException($"{patternAsString} invalid URL");
        }

        if (pattern.Fragment.Length > 0)
        {
            throw new ArgumentException($"{patternAsString} can not contain fragments");
        }

        if (pattern.Query.Length > 0)
        {
            throw new ArgumentException($"{patternAsString} can not contain query arguments");
        }

        return pattern;
    }

    private bool Match(Uri pattern, Uri reference)
    {
        if (pattern.Scheme != reference.Scheme ||
            pattern.Port != reference.Port ||
            pattern.Host != reference.Host ||
            reference.AbsolutePath.Contains("%2f"))
        {
            return false;
        }

        if (!pattern.AbsolutePath.EndsWith("/"))
        {
            return pattern.AbsolutePath == reference.AbsolutePath;
        }

        return pattern.Segments.SequenceEqual(reference.Segments.Take(pattern.Segments.Length));
    }
}