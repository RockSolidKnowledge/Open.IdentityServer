// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Open.IdentityServer.EntityFramework.DbContexts;
using Open.IdentityServer.EntityFramework.Options;
using Open.IdentityServer.EntityFramework.Stores;
using Xunit;

namespace Open.IdentityServer.EntityFramework.IntegrationTests.Stores.Compatibility;

public class IdentityServerIdentityProviderStoreTests : IntegrationTest<IdentityServerIdentityProviderStoreTests, ConfigurationDbContext, ConfigurationStoreOptions>
{
    public IdentityServerIdentityProviderStoreTests(DatabaseProviderFixture<ConfigurationDbContext> fixture) : base(fixture)
    {
        foreach (var row in TestDatabaseProviders)
        {
            using var context = new ConfigurationDbContext(row.Data, StoreOptions);
            context.Database.EnsureCreated();
        }
    }

    private static Entities.IdentityServerIdentityProvider CreateEntity(string scheme) => new()
    {
        Scheme = scheme,
        DisplayName = $"{scheme} display",
        Type = "oidc",
        Enabled = true,
        Properties = "{}",
        Created = new DateTime(2020, 01, 01, 12, 0, 0, DateTimeKind.Utc),
    };

    [Theory, MemberData(nameof(TestDatabaseProviders))]
    public async Task GetAllIdentityProviders_WhenNone_ShouldReturnEmpty(DbContextOptions<ConfigurationDbContext> options)
    {
        await using var context = await CreateCleanContext(options);
        var sut = new IdentityServerIdentityProviderStore(context);

        var result = await sut.GetAllIdentityProviders();

        result.Should().BeEmpty();
    }

    [Theory, MemberData(nameof(TestDatabaseProviders))]
    public async Task GetAllIdentityProviders_WhenExist_ShouldReturnAllMapped(DbContextOptions<ConfigurationDbContext> options)
    {
        await using (var seed = await CreateCleanContext(options))
        {
            seed.IdentityProviders.AddRange(CreateEntity("get-all-a"), CreateEntity("get-all-b"));
            await seed.SaveChangesAsync();
        }

        await using var context = new ConfigurationDbContext(options, StoreOptions);
        var sut = new IdentityServerIdentityProviderStore(context);

        var result = (await sut.GetAllIdentityProviders()).ToList();

        result.Select(x => x.Scheme).Should().Contain(["get-all-a", "get-all-b"]);
        result.Single(x => x.Scheme == "get-all-a").DisplayName.Should().Be("get-all-a display");
    }

    [Theory, MemberData(nameof(TestDatabaseProviders))]
    public async Task GetIdentityProviderByScheme_WhenExists_ShouldReturnMapped(DbContextOptions<ConfigurationDbContext> options)
    {
        await using (var seed = await CreateCleanContext(options))
        {
            seed.IdentityProviders.AddRange(CreateEntity("by-scheme-a"), CreateEntity("by-scheme-b"));
            await seed.SaveChangesAsync();
        }

        await using var context = new ConfigurationDbContext(options, StoreOptions);
        var sut = new IdentityServerIdentityProviderStore(context);

        var result = await sut.GetIdentityProviderByScheme("by-scheme-b");

        result.Should().NotBeNull();
        result.Scheme.Should().Be("by-scheme-b");
        result.Type.Should().Be("oidc");
        result.Enabled.Should().BeTrue();
    }

    [Theory, MemberData(nameof(TestDatabaseProviders))]
    public async Task GetIdentityProviderByScheme_WhenMissing_ShouldReturnNull(DbContextOptions<ConfigurationDbContext> options)
    {
        await using var context = await CreateCleanContext(options);
        var sut = new IdentityServerIdentityProviderStore(context);

        var result = await sut.GetIdentityProviderByScheme("does-not-exist");

        result.Should().BeNull();
    }
    
    private async Task<ConfigurationDbContext> CreateCleanContext(DbContextOptions<ConfigurationDbContext> options)
    {
        ConfigurationDbContext context = new ConfigurationDbContext(options, StoreOptions);
        await context.Database.EnsureDeletedAsync();
        await context.Database.EnsureCreatedAsync();
        return context;
    }
}
