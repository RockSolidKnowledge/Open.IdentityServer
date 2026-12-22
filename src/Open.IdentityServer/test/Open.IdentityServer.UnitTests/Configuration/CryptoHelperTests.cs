using AwesomeAssertions;
using Open.IdentityServer.Configuration;
using System;
using Xunit;

namespace Open.IdentityServer.UnitTests.Configuration;

public class CryptoHelperTests
{
    [Theory]
    [InlineData("RS256")]
    [InlineData("RS384")]
    [InlineData("RS512")]
    [InlineData("PS256")]
    [InlineData("PS384")]
    [InlineData("PS512")]
    public void IsRsaAlgorithm_ShouldReturnTrueForRsaAlgorithms(string algorithm)
    {
        algorithm.IsRsaAlgorithm().Should().BeTrue();
    }

    [Theory]
    [InlineData("ES256")]
    [InlineData("ES384")]
    [InlineData("ES512")]
    [InlineData("HS256")]
    [InlineData("AES256")]
    public void IsRsaAlgorithm_ShouldReturnFalseForNonRsaAlgorithms(string algorithm)
    {
        algorithm.IsRsaAlgorithm().Should().BeFalse();
    }

    [Theory]
    [InlineData("ES256")]
    [InlineData("ES384")]
    [InlineData("ES521")]
    public void IsEcAlgorithm_ShouldReturnTrueForEcAlgorithms(string algorithm)
    {
        algorithm.IsEcAlgorithm().Should().BeTrue();
    }

    [Theory]
    [InlineData("RS256")]
    [InlineData("RS384")]
    [InlineData("RS512")]
    [InlineData("PS256")]
    [InlineData("PS384")]
    [InlineData("PS512")]
    [InlineData("HS256")]
    [InlineData("AES256")]
    public void IsEcAlgorithm_ShouldReturnFalseForNonEcAlgorithms(string algorithm)
    {
        algorithm.IsEcAlgorithm().Should().BeFalse();
    }

    [Theory]
    [InlineData("ES256", "P-256")]
    [InlineData("ES384", "P-384")]
    [InlineData("ES512", "P-521")]
    public void GetCurveNameForAlgorithm_ShouldReturnCorrectCurveNameForEcAlgorithms(string algorithm, string expectedCurveName)
    {
        algorithm.GetCurveNameForAlgorithm().Should().Be(expectedCurveName);
    }

    [Theory]
    [InlineData("RS256")]
    [InlineData("RS384")]
    [InlineData("RS512")]
    [InlineData("PS256")]
    [InlineData("PS384")]
    [InlineData("PS512")]
    [InlineData("HS256")]
    [InlineData("AES256")]
    public void GetCurveNameForAlgorithm_ShouldThrowNotSupportedExceptionForNonEcAlgorithms(string algorithm)
    {
        Action act = () => algorithm.GetCurveNameForAlgorithm();
        act.Should().Throw<NotSupportedException>();
    }

    // The access token and the expected values are the examples in the OpenID Connect Token Hash Algorithm
    // Implementer's Guide (draft 00), section 3; RS256 is the control from OpenID Connect Core.
    [Theory]
    [InlineData("RS256", "xsZZrUssMXjL3FBlzoSh2g")]
    [InlineData("ML-DSA-44", "sB_U72jyb0WgtX8TsVoqJnm6CD295W9gfSDRxkilB3I")]
    [InlineData("ML-DSA-65", "sB_U72jyb0WgtX8TsVoqJnm6CD295W9gfSDRxkilB3I")]
    [InlineData("ML-DSA-87", "sB_U72jyb0WgtX8TsVoqJnm6CD295W9gfSDRxkilB3I")]
    public void CreateHashClaimValue_ShouldMatchTheDraftExamples(string algorithm, string expected)
    {
        Assert.SkipWhen(algorithm.StartsWith("ML-DSA-") && !System.Security.Cryptography.Shake256.IsSupported,
            "SHAKE256 is not supported on this platform");

        CryptoHelper.CreateHashClaimValue("YmJiZTAwYmYtMzgyOC00NzhkLTkyOTItNjJjNDM3MGYzOWIy9sFhvH8K_x8UIHj1osisS57f5DduL", algorithm)
            .Should().Be(expected);
    }
}
