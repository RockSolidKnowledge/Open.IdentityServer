using System;
using System.Collections.Generic;
using System.Text.Json;
using AwesomeAssertions;
using Open.IdentityServer.Extensions;
using Xunit;

namespace Open.IdentityServer.UnitTests.Extensions;

public class JsonWebKeyExtensionsTests
{
    [Theory]
    [InlineData("RSA")]
    [InlineData("EC")]
    [InlineData("AKP")]
    public void PublicKey_ShouldNotContainPrivateKeyMaterial(string keyType)
    {
        var jwk = JsonSerializer.SerializeToElement(CreatePublicKey(keyType));

        jwk.JsonWebKeyJsonContainsPrivateKeyMaterial().Should().BeFalse();
    }

    public static IEnumerable<object[]> SensitiveParameters()
    {
        string[] keyTypes = ["RSA", "EC", "AKP"];
        string[] parameters = ["d", "dp", "dq", "p", "q", "qi", "oth", "priv", "k"];
        string[] jsonValues = ["\"AQ\"", "\"\"", "\" \"", "null"];

        foreach (var keyType in keyTypes)
        foreach (var parameter in parameters)
        foreach (var jsonValue in jsonValues)
            yield return [keyType, parameter, jsonValue];
    }

    [Theory]
    [MemberData(nameof(SensitiveParameters))]
    public void SensitiveParameter_ShouldBeDetected(
        string keyType, string parameter, string jsonValue)
    {
        var properties = CreatePublicKey(keyType);
        properties[parameter] = JsonSerializer.Deserialize<JsonElement>(jsonValue);
        var jwk = JsonSerializer.SerializeToElement(properties);

        jwk.JsonWebKeyJsonContainsPrivateKeyMaterial().Should().BeTrue();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""[{"r":"AQ","d":"AQ","t":"AQ"}]""")]
    public void RsaOtherPrimes_ShouldBeDetected(string otherPrimesJson)
    {
        var properties = CreatePublicKey("RSA");
        properties["oth"] = JsonSerializer.Deserialize<JsonElement>(otherPrimesJson);
        var jwk = JsonSerializer.SerializeToElement(properties);

        jwk.JsonWebKeyJsonContainsPrivateKeyMaterial().Should().BeTrue();
    }

    [Theory]
    [InlineData("oct")]
    [InlineData("unknown")]
    [InlineData("")]
    public void UnsupportedKeyType_ShouldThrow(string keyType)
    {
        var jwk = JsonSerializer.SerializeToElement(new { kty = keyType });

        Action act = () => jwk.JsonWebKeyJsonContainsPrivateKeyMaterial();

        act.Should().ThrowExactly<UnsupportedJwkTypeException>();
    }

    private static Dictionary<string, object> CreatePublicKey(string keyType)
    {
        var properties = new Dictionary<string, object> { ["kty"] = keyType };

        switch (keyType)
        {
            case "RSA":
                properties["n"] = "AQ";
                properties["e"] = "AQAB";
                break;
            case "EC":
                properties["crv"] = "P-256";
                properties["x"] = "AQ";
                properties["y"] = "AQ";
                break;
            case "AKP":
                properties["alg"] = "ML-DSA-44";
                properties["pub"] = "AQ";
                break;
            default:
                throw new ArgumentException("Unsupported test key type", nameof(keyType));
        }

        return properties;
    }
}