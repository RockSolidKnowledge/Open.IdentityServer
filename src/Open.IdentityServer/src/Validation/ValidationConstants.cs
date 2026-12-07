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
        /// <summary></summary>
        public const string DefaultErrorMessage = "DPoP Proof invalid";
        /// <summary></summary>
        public const string MultipleDPoPHeadersPresent = "Multiple DPoP Proofs present";
        /// <summary></summary>
        public const string ClientRequiresDPoPProof = "Client requires DPoP proof";
        /// <summary></summary>
        public const string DPoPProofHeaderMissingOrEmpty = "DPoP Proof header is missing or empty";
        /// <summary></summary>
        public const string DPoPProofTokenMalformed = "DPoP Proof token is malformed";
        /// <summary></summary>
        public const string DPoPProofTokenHeaderAlgMissing = "DPoP proof header doesn't contain 'alg' claim";
        /// <summary></summary>
        public const string DPoPProofTokenHeaderJwkMissing = "DPoP proof header doesn't contain 'jwk' JSON object";
        /// <summary></summary>
        public const string DPoPProofTokenHeaderJwkParsingFailed = "DPoP proof header 'jwk' malformed";
        /// <summary></summary>
        public const string DPoPProofTokenHeaderJwkContainsPrivateKey = "DPoP proof header 'jwk' must not contain private key";
        /// <summary></summary>
        public const string DPoPProofTokenValidationFailed = "DPoP proof token validation failed";
        /// <summary></summary>
        public const string DPoPProofTokenMissingHtmOrHtu = "DPoP Proof missing 'htm' or 'htu' claim";
        /// <summary></summary>
        public const string DPoPProofTokenHtmClaimInvalid = "DPoP Proof  'htm' invalid";
        /// <summary></summary>
        public const string DPoPProofTokenHtuClaimInvalid = "DPoP Proof 'htu' invalid";
        /// <summary></summary>
        public const string DPoPProofTokenIatClaimMissing = "DPoP Proof 'iat' missing";
        /// <summary></summary>
        public const string DPoPProofTokenIatClaimInvalid = "DPoP Proof 'iat' invalid";
        /// <summary></summary>
        public const string DPoPProofTokenNonceClaimMissing = "DPoP Proof 'nonce' missing";
        /// <summary></summary>
        public const string DPoPProofTokenNonceClaimInvalid = "DPoP Proof 'nonce' invalid";
        /// <summary></summary>
        public const string DPoPProofTokenJtiClaimMissing = "DPoP Proof 'jti' missing";
        /// <summary></summary>
        public const string DPoPProofTokenReplayDetected = "DPoP Proof replay detected";
        /// <summary></summary>
        public const string DPoPProofTokenAthClaimMissing = "DPoP Proof 'ath' missing";
        /// <summary></summary>
        public const string DPoPProofTokenAthClaimInvalid = "DPoP Proof 'ath' invalid";
        /// <summary></summary>
        public const string DPoPAccessTokenCnfClaimMissing = "DPoP Access Token 'cnf' missing";
        /// <summary></summary>
        public const string DPoPAccessTokenCnfClaimInvalid = "DPoP Access Token 'cnf' invalid";
        /// <summary></summary>
        public const string DPoPProofDoesntMatchBound = "DPoP Proof doesn't match bound proof public key";
        /// <summary></summary>
        public const string CantBeUpgradedToDPoP = "DPoP proof can't be used on subsequent token requests";
        /// <summary></summary>
        public const string CantBeDowngradedToBearer = "DPoP proof is required for subsequent token requests";
        /// <summary></summary>
        public const string UnsupportedDPoPSigningAlgorithm = "DPoP proof signed with unsupported algorithm";
    }
}