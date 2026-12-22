// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

namespace Open.IdentityServer.Validation;

/// <summary>
/// Constants for validation services
/// </summary>
public class ValidationConstants
{
    /// <summary>
    /// Token endpoint error descriptions.
    /// </summary>
    public static class DPoPErrorDescriptions
    {
#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member
        public const string DefaultErrorMessage = "DPoP Proof invalid";
        public const string MultipleDPoPHeadersPresent = "Multiple DPoP Proofs present";
        public const string ClientRequiresDPoPProof = "Client requires DPoP proof";
        public const string DPoPProofHeaderMissingOrEmpty = "DPoP Proof header is missing or empty";
        public const string DPoPProofTokenMalformed = "DPoP Proof token is malformed";
        public const string DPoPProofTokenHeaderAlgMissing = "DPoP proof header doesn't contain 'alg' claim";
        public const string DPoPProofTokenHeaderJwkMissing = "DPoP proof header doesn't contain 'jwk' JSON object";
        public const string DPoPProofTokenHeaderJwkParsingFailed = "DPoP proof header 'jwk' malformed";
        public const string DPoPProofTokenHeaderJwkUnsupportedTypeFailed = "DPoP proof header 'jwk' of unsupported type";
        public const string DPoPProofTokenHeaderJwkContainsPrivateKey = "DPoP proof header 'jwk' must not contain private key";
        public const string DPoPProofTokenValidationFailed = "DPoP proof token validation failed";
        public const string DPoPProofTokenMissingHtmOrHtu = "DPoP Proof missing 'htm' or 'htu' claim";
        public const string DPoPProofTokenHtmClaimInvalid = "DPoP Proof  'htm' invalid";
        public const string DPoPProofTokenHtuClaimInvalid = "DPoP Proof 'htu' invalid";
        public const string DPoPProofTokenIatClaimMissing = "DPoP Proof 'iat' missing";
        public const string DPoPProofTokenIatClaimInvalid = "DPoP Proof 'iat' invalid";
        public const string DPoPProofTokenNonceClaimMissing = "DPoP Proof 'nonce' missing";
        public const string DPoPProofTokenNonceClaimInvalid = "DPoP Proof 'nonce' invalid";
        public const string DPoPProofTokenJtiClaimMissing = "DPoP Proof 'jti' missing";
        public const string DPoPProofTokenReplayDetected = "DPoP Proof replay detected";
        public const string DPoPProofTokenAthClaimMissing = "DPoP Proof 'ath' missing";
        public const string DPoPProofTokenAthClaimInvalid = "DPoP Proof 'ath' invalid";
        public const string DPoPAccessTokenCnfClaimMissing = "DPoP Access Token 'cnf' missing";
        public const string DPoPAccessTokenCnfClaimInvalid = "DPoP Access Token 'cnf' invalid";
        public const string DPoPProofDoesntMatchBound = "DPoP Proof doesn't match bound proof public key";
        public const string CantBeUpgradedToDPoP = "DPoP proof can't be used on subsequent token requests";
        public const string CantBeDowngradedToBearer = "DPoP proof is required for subsequent token requests";
        public const string UnsupportedDPoPSigningAlgorithm = "DPoP proof signed with unsupported algorithm";
#pragma warning restore CS1591 // Missing XML comment for publicly visible type or member
    }
}