// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Moq;
using Open.IdentityServer.Configuration;
using Open.IdentityServer.Models;
using Open.IdentityServer.Storage.Models;
using Open.IdentityServer.Storage.Services;
using Open.IdentityServer.Stores;
using Xunit;

#nullable enable
namespace Open.IdentityServer.UnitTests.Stores.ClientInitiatedMetadata;

public class ClientInitiatedMetadataDocumentLoaderTests
{
    private readonly Mock<IMapClientMetadataDocumentToClient> mapper = new ();
    private readonly Mock<IClientMetadataDocumentClient> documentClient = new ();
    private readonly Mock<IMemoryCache> cache = new();
    private readonly IdentityServerOptions options = new();
    private readonly Mock<ILogger<ClientInitiatedMetadataDocumentLoader>> logger = new();

    [Fact]
    public async Task
        Load_when_called_with_uri_that_references_a_client_metadata_document_should_load_and_map_to_client()
    {
        CancellationToken ct = new CancellationToken(false); 
        Uri documentUri = new Uri("https://identityserver.com/clients/hrApp.json");

        Client expectedClient = SetupWithCaching(documentUri, null, false);
        
        var sut = CreateSut();
        
        SetupCachedEntry(sut, documentUri);

        Client? client = await sut.Load(documentUri,ct);
        
        client.Should().Be(expectedClient);
    }

    
    [Fact]
    public async Task
        Load_when_called_with_uri_that_references_a_client_metadata_document_with_no_source_caching_set_should_cache_client_for_default_duration()
    {
        CancellationToken ct = new CancellationToken(false); 
        Uri documentUri = new Uri("https://identityserver.com/clients/hrApp.json");

        Client expectedClient = SetupWithCaching(documentUri, null, false);
        
        var sut = CreateSut();
        
        var cachedEntry = SetupCachedEntry(sut, documentUri);

        Client? client = await sut.Load(documentUri,ct);

        cachedEntry.Object.Value.Should().Be(expectedClient);
        cachedEntry.Object.AbsoluteExpirationRelativeToNow.Should()
            .Be(options.ClientInitiatedMetadataDocuments.Caching.Default);
    }
    
    [Fact]
    public async Task
        Load_when_called_with_uri_that_references_a_client_metadata_document_with_source_caching_set_to_no_store_should_not_cache_client_for_default_duration()
    {
        CancellationToken ct = new CancellationToken(false); 
        Uri documentUri = new Uri("https://identityserver.com/clients/hrApp.json");

        Client expectedClient = SetupWithCaching(documentUri, null, true);
        
        var sut = CreateSut();
        
        var cachedEntry = SetupCachedEntry(sut, documentUri);

        Client? client = await sut.Load(documentUri,ct);

        cachedEntry.Object.Value.Should().BeNull();
    }
    
    [Theory]
    [InlineData(21,20,60,21)] // Set to 21, its greater than 20 and less than 60
    [InlineData(19,20,60,20)] // set to 19, its lower than 20 so set to 20
    [InlineData(61,20,60,60)] // set to 61, its higher than 60 so set to 60
    public async Task
        Load_when_called_with_uri_that_references_a_client_metadata_document_with_source_caching_set_store_should_cache_client_inside_bounds(int cacheDurationInSeconds, int min , int max , int expectedCacheDuration)
    {
        CancellationToken ct = new CancellationToken(false); 
        Uri documentUri = new Uri("https://identityserver.com/clients/hrApp.json");

        options.ClientInitiatedMetadataDocuments.Caching = new(
            TimeSpan.FromSeconds(min),
            TimeSpan.FromSeconds(max),
            TimeSpan.FromSeconds(90));
        
        Client expectedClient = SetupWithCaching(documentUri, TimeSpan.FromSeconds(cacheDurationInSeconds), false);
        
        var sut = CreateSut();
        
        var cachedEntry = SetupCachedEntry(sut, documentUri);

        Client? client = await sut.Load(documentUri,ct);

        cachedEntry.Object.Value.Should().Be(expectedClient);
        cachedEntry.Object.AbsoluteExpirationRelativeToNow.Should().Be(TimeSpan.FromSeconds(expectedCacheDuration));
    }
    
    [Fact]
    public async Task
        Load_when_called_with_uri_that_references_a_client_metadata_document_should_load_and_map_to_client_and_remove_from_loader()
    {
        CancellationToken ct = new CancellationToken(false); 
        Uri documentUri = new Uri("https://identityserver.com/clients/hrApp.json");

        Client expectedClient = SetupWithCaching(documentUri, null, false);
        
        var sut = CreateSut();
        
        SetupCachedEntry(sut, documentUri);

        Client? client = await sut.Load(documentUri,ct);
        
        client.Should().Be(expectedClient);
        
        sut.Loaders.Count.Should().Be(0);
    }

    private Mock<ICacheEntry> SetupCachedEntry(ClientInitiatedMetadataDocumentLoader sut, Uri documentUri)
    {
        Mock<ICacheEntry> cachedEntry = new Mock<ICacheEntry>();
        cachedEntry.SetupProperty(ce => ce.Value);
        cachedEntry.SetupProperty(ce => ce.AbsoluteExpirationRelativeToNow);
        cache.Setup(c => c.CreateEntry(sut.CreateCacheKey(documentUri)))
            .Returns(cachedEntry.Object);
        return cachedEntry;
    }

    private Client SetupWithCaching(Uri documentUri , TimeSpan? ttl , bool noStore)
    {
        string expectedDocumentText = $$"""
                                        {
                                            "client_name":"test"
                                        }
                                        """;
        ClientMetadataDocument expectedMetadataDocument = new ClientMetadataDocument();
        Client expectedClient = new Client();

        documentClient.Setup(dc => dc.GetDocument(documentUri, CancellationToken.None))
            .ReturnsAsync(new GetClientMetadataDocumentResult(expectedDocumentText,ttl,noStore));

        mapper.Setup(m => m.Map(It.Is<ClientMetadataDocument>(cmd => cmd.ClientName == "test")))
            .Returns(expectedClient);

        return expectedClient;
    }
    
    private Client SetupToObserveNoConcurrentLoad(Uri documentUri , Task<GetClientMetadataDocumentResult> loadResult)
    {
        ClientMetadataDocument expectedMetadataDocument = new ClientMetadataDocument();
        Client expectedClient = new Client();

        documentClient.Setup(dc => dc.GetDocument(documentUri, CancellationToken.None))
            .Returns(loadResult);

        mapper.Setup(m => m.Map(It.IsAny<ClientMetadataDocument>()))
            .Returns(expectedClient);

        return expectedClient;
    }
    
    [Fact]
    public async Task
        Load_when_called_twice_with_same_uri_concurrently_and_not_in_cache__should_only_load_once()
    {
        CancellationToken ct = new CancellationToken(false); 
        Uri documentUri = new Uri("https://identityserver.com/clients/hrApp.json");
        string expectedDocumentText = $$"""
                                        {
                                            "client_name":"test"
                                        }
                                       """;
        TaskCompletionSource<GetClientMetadataDocumentResult> load = new ();
        SetupToObserveNoConcurrentLoad(documentUri, load.Task);
        
        var sut = CreateSut();

        SetupCachedEntry(sut, documentUri);
        
        ValueTask<Client?> firstLoad = sut.Load(documentUri,ct);
        ValueTask<Client?> secondLoad = sut.Load(documentUri, ct);

        sut.Loaders.Count.Should().Be(1);
        load.SetResult(new GetClientMetadataDocumentResult(expectedDocumentText,TimeSpan.FromSeconds(10),false));

        await Task.WhenAll([firstLoad.AsTask(), secondLoad.AsTask()]);
        
        documentClient.Verify(dc => dc.GetDocument(documentUri,ct),Times.Once);
    }
    
    [Fact]
    public async Task
        Load_when_called_with_uri_that_references_client_metadata_document_that_can_not_be_deserialized_should_return_null()
    {
        CancellationToken ct = new CancellationToken(false); 
        Uri documentUri = new Uri("https://identityserver.com/clients/hrApp.json");
        string expectedDocumentText = $$"""
                                        {
                                            "client_name":"test"
                                        """;

        documentClient.Setup(dc => dc.GetDocument(documentUri, ct))
            .ReturnsAsync( new GetClientMetadataDocumentResult(expectedDocumentText,null,false));
        
        var sut = CreateSut();

        Client? client = await sut.Load(documentUri,ct);

        client.Should().BeNull();
    }
    
    [Fact]
    public async Task
        Load_when_called_with_uri_that_references_client_metadata_document_that_can_not_be_loaded_should_return_null()
    {
        CancellationToken ct = new CancellationToken(false); 
        Uri documentUri = new Uri("https://identityserver.com/clients/hrApp.json");

        documentClient
            .Setup(dc => dc.GetDocument(documentUri, ct))
            .Throws(new ClientMetadataDocumentGetException("Failed to load"));
        
        var sut = CreateSut();

        Client? client = await sut.Load(documentUri,ct);

        client.Should().BeNull();
    }

    [Fact]
    public async Task Load_when_called_with_uri_that_is_in_cache_should_return_cache_value()
    {
        Uri documentUri = new Uri("https://identityserver.com/clients/hrApp.json");

        var sut = CreateSut();
        object? client = new Client();
        cache.Setup(c => c.TryGetValue(sut.CreateCacheKey(documentUri), out client))
            .Returns(true);

        Client? loadedClient = await sut.Load(documentUri, CancellationToken.None);

        loadedClient.Should().Be(client);
    }
    
    private ClientInitiatedMetadataDocumentLoader CreateSut()
    {
        return new ClientInitiatedMetadataDocumentLoader(
            mapper.Object,
            documentClient.Object,
            cache.Object,
            options,
            logger.Object);
    }

}