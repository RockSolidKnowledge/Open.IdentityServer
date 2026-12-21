using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Open.IdentityServer.Validation;
using Xunit;

namespace Open.IdentityServer.UnitTests.Validation.Default;

public class SimpleClientInitiatedMetadataDocumentReferenceTrustValidatorTests
{
    [Theory]
    [InlineData("https://trusted.example/clients/app.json", true)]
    [InlineData("https://TRUSTED.example:443/clients/app.json", true)]
    [InlineData("https://trusted.example/clients/app.json/child", false)]
    [InlineData("https://trusted.example/clients/App.json", false)]
    [InlineData("https://trusted.example/clients/app.json2", false)]
    [InlineData("https://trusted.example:8443/clients/app.json", false)]
    [InlineData("https://sub.trusted.example/clients/app.json", false)]
    [InlineData("https://trusted.example.evil.test/clients/app.json", false)]
    [InlineData("https://other.example/clients/app.json", false)]
    public async Task IsTrusted_with_exact_path_matches_only_the_configured_uri(string reference, bool expected)
    {
        var sut = CreateSut(PermitWhen.Matched, "https://trusted.example/clients/app.json");

        (await sut.IsTrusted(new Uri(reference))).Should().Be(expected);
    }

    [Theory]
    [InlineData("https://trusted.example/clients/", true)]
    [InlineData("https://trusted.example/clients/app.json", true)]
    [InlineData("https://trusted.example/clients/team/app.json", true)]
    [InlineData("https://trusted.example/clients", false)]
    [InlineData("https://trusted.example/clients-other/app.json", false)]
    [InlineData("https://trusted.example/Clients/app.json", false)]
    public async Task IsTrusted_with_trailing_slash_matches_only_the_directory_and_descendants(string reference, bool expected)
    {
        var sut = CreateSut(PermitWhen.Matched, "https://trusted.example/clients/");

        (await sut.IsTrusted(new Uri(reference))).Should().Be(expected);
    }

    [Theory]
    [InlineData("https://trusted.example/")]
    [InlineData("https://trusted.example/clients/app.json")]
    public async Task IsTrusted_with_root_rule_matches_any_path_on_the_host(string reference)
    {
        var sut = CreateSut(PermitWhen.Matched, "https://trusted.example/");

        (await sut.IsTrusted(new Uri(reference))).Should().BeTrue();
    }

    [Fact]
    public async Task IsTrusted_with_non_default_port_requires_the_same_port()
    {
        var sut = CreateSut(PermitWhen.Matched, "https://trusted.example:8443/clients/");

        (await sut.IsTrusted(new Uri("https://trusted.example:8443/clients/app.json"))).Should().BeTrue();
        (await sut.IsTrusted(new Uri("https://trusted.example/clients/app.json"))).Should().BeFalse();
    }

    [Theory]
    [InlineData(PermitWhen.Matched, "https://trusted.example/clients/app.json", true)]
    [InlineData(PermitWhen.Matched, "https://other.example/clients/app.json", false)]
    [InlineData(PermitWhen.NotMatched, "https://trusted.example/clients/app.json", false)]
    [InlineData(PermitWhen.NotMatched, "https://other.example/clients/app.json", true)]
    [InlineData(PermitWhen.Matched,"https%3A%2F%2Ftrusted.example%2Fclients%2Fapps%2Fexample.json",true)]
    public async Task IsTrusted_applies_permit_mode(PermitWhen permit, string reference, bool expected)
    {
        var sut = CreateSut(permit, "https://trusted.example/clients/");

        reference = Uri.UnescapeDataString(reference);
        (await sut.IsTrusted(new Uri(reference))).Should().Be(expected);
    }
    
    [Fact]
    public async Task IsTrusted_when_uri_tries_to_leave_matched_root_with_encoded_url_should_fail()
    {
        var sut = CreateSut(PermitWhen.Matched, "https://trusted.com/configurations/");

        (await sut.IsTrusted(new Uri("https://trusted.com/configurations/../danger/app.json"))).Should().BeFalse();
    }
    
    [Fact]
    public async Task IsTrusted_when_multiple_patterns_are_configured_matches_any_pattern()
    {
        var sut = CreateSut(PermitWhen.Matched, "https://first.example/", "https://second.example/clients/");

        (await sut.IsTrusted(new Uri("https://second.example/clients/app.json"))).Should().BeTrue();
    }

    [Fact]
    public async Task IsTrusted_with_default_options_denies_all_references()
    {
        var sut = new SimpleClientInitiatedMetadataDocumentReferenceTrustValidator(
            new OptionsWrapper<SimpleClientInitiatedMetadataDocumentReferencePathTrustValidatorOptions>(new SimpleClientInitiatedMetadataDocumentReferencePathTrustValidatorOptions()));

        (await sut.IsTrusted(new Uri("https://trusted.example/clients/app.json"))).Should().BeFalse();
    }

    
    [Theory]
    [InlineData("https://*.example/clients/")]
    [InlineData("https://trusted.example/clients/?query=1")]
    [InlineData("https://trusted.example/clients/#fragment")]
    [InlineData("not a uri")]
    public void Constructor_rejects_invalid_patterns(string pattern)
    {
        Action create = () => CreateSut(PermitWhen.Matched, pattern);

        create.Should().Throw<ArgumentException>();
    }

    private static SimpleClientInitiatedMetadataDocumentReferenceTrustValidator CreateSut(
        PermitWhen permit,
        params string[] patterns)
    {
        return new SimpleClientInitiatedMetadataDocumentReferenceTrustValidator(
            new OptionsWrapper<SimpleClientInitiatedMetadataDocumentReferencePathTrustValidatorOptions>(
            new SimpleClientInitiatedMetadataDocumentReferencePathTrustValidatorOptions
            {
                Permit = permit,
                MatchingUris = patterns
            }));
    }
}





