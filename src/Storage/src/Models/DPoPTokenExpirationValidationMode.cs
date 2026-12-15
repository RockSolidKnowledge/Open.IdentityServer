// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

namespace Open.IdentityServer.Models;

/// <summary>
/// Enum representing the DPoP expiration validation modes available
/// </summary>
public enum DPoPTokenExpirationValidationMode
{
    /// <summary>
    /// DPoP token shouldn't be validated using 'iat' or 'nonce'
    /// </summary>
    Custom = 0,

    /// <summary>
    /// DPoP token should be validated using 'iat' claim
    /// </summary>
    Iat = 1,

    /// <summary>
    /// DPoP token should be validated using 'nonce' claim
    /// </summary>
    Nonce = 2,

    /// <summary>
    /// DPoP token should be validated using 'iat' and 'nonce' claims
    /// </summary>
    IatAndNonce = Iat + Nonce,
}