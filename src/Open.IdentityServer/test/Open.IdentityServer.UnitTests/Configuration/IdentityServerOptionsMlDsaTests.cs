// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using AwesomeAssertions;
using Microsoft.IdentityModel.Tokens;
using Open.IdentityServer.Configuration;
using Xunit;

namespace Open.IdentityServer.UnitTests.Configuration;

public class IdentityServerOptionsMlDsaTests
{
    [Fact]
    public void Default_request_object_signing_algorithms_should_not_include_ml_dsa()
    {
        // Adding ML-DSA signing keys must not change which request objects every server advertises and accepts:
        // the default stays the nine algorithms the option documents.
        new IdentityServerOptions().SupportedRequestObjectSigningAlgorithms.Should().BeEquivalentTo(
        [
            SecurityAlgorithms.RsaSha256, SecurityAlgorithms.RsaSha384, SecurityAlgorithms.RsaSha512,
            SecurityAlgorithms.RsaSsaPssSha256, SecurityAlgorithms.RsaSsaPssSha384, SecurityAlgorithms.RsaSsaPssSha512,
            SecurityAlgorithms.EcdsaSha256, SecurityAlgorithms.EcdsaSha384, SecurityAlgorithms.EcdsaSha512
        ]);
    }
}
