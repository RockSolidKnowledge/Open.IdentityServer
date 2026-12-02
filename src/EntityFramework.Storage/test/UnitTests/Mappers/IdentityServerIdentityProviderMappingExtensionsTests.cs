// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using AwesomeAssertions;
using Open.IdentityServer.EntityFramework.Mappers;
using Xunit;

namespace Open.IdentityServer.EntityFramework.UnitTests.Mappers;

public class IdentityServerIdentityProviderMappingExtensionsTests
{
    [Fact]
    public void ToModel_ProducesModelWithCorrectFields()
    {
        Entities.IdentityServerIdentityProvider entity = new()
        {
            Id = 7,
            Scheme = "fake-scheme",
            DisplayName = "Fake Provider",
            Type = "oidc",
            Enabled = false,
            Properties = "{\"authority\":\"https://example.com\"}",
            Created = new DateTime(2020, 01, 01, 12, 0, 0, DateTimeKind.Utc),
            LastAccessed = new DateTime(2020, 02, 01, 12, 0, 0, DateTimeKind.Utc),
            NonEditable = true,
            Updated = new DateTime(2020, 03, 01, 12, 0, 0, DateTimeKind.Utc),
        };

        Models.IdentityServerIdentityProvider model = entity.ToModel();

        model.Should().BeEquivalentTo(entity);
    }

    [Fact]
    public void ToModel_WhenOptionalFieldsNull_MapsNulls()
    {
        Entities.IdentityServerIdentityProvider entity = new()
        {
            Scheme = "fake-scheme",
            Type = "oidc",
        };

        Models.IdentityServerIdentityProvider model = entity.ToModel();

        model.DisplayName.Should().BeNull();
        model.Properties.Should().BeNull();
        model.LastAccessed.Should().BeNull();
        model.Updated.Should().BeNull();
        model.Enabled.Should().BeTrue();
    }
}
