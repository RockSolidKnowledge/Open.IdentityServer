// Copyright (c) 2026, Rock Solid Knowledge Ltd
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

#nullable enable
using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Mockly;
using Open.IdentityServer.Stores;
using Xunit;

namespace Open.IdentityServer.UnitTests.Stores.ClientInitiatedMetadata;

public class ClientMetadataDocumentHttpClientTests
{
    [Fact]
    public async Task GetDocument_when_called_should_load_the_requested_document()
    {
        Uri metadataUrl = new("https://identityserver.com/clients/hrApp.json");
        CancellationTokenSource cts = new CancellationTokenSource();
        CancellationToken ct = cts.Token;
        const string expectedDocument = """{"client_name":"test"}""";
        
        HttpMock http = SetupMock(metadataUrl, expectedDocument);

        var sut = new ClientMetadataDocumentHttpClient(http.GetClient());

        GetClientMetadataDocumentResult getDocumentResult = await sut.GetDocument(metadataUrl, ct);

        getDocumentResult.Document.Should().Be(expectedDocument);
    }
    
    [Fact]
    public async Task GetDocument_when_called_should_return_document_lifetime()
    {
        Uri metadataUrl = new("https://identityserver.com/clients/hrApp.json");
        const string expectedDocument = """{"client_name":"test"}""";
        TimeSpan expectedMaxAge = TimeSpan.FromMinutes(23);

        HttpMock http = SetupMock(metadataUrl, expectedDocument,
            $"max-age={expectedMaxAge.TotalSeconds.ToString(CultureInfo.InvariantCulture)}");
        
        var sut = new ClientMetadataDocumentHttpClient(http.GetClient());

        GetClientMetadataDocumentResult getDocumentResult = await sut.GetDocument(metadataUrl, 
            CancellationToken.None);

        getDocumentResult.TimeToLive.Should().Be(expectedMaxAge);
        getDocumentResult.NoCache.Should().Be(false);
    }
    
    [Fact]
    public async Task GetDocument_when_called_should_return_no_store()
    {
        Uri metadataUrl = new("https://identityserver.com/clients/hrApp.json");
        const string expectedDocument = """{"client_name":"test"}""";
        
        HttpMock http = SetupMock(metadataUrl, expectedDocument, $"no-store");
        
        var sut = new ClientMetadataDocumentHttpClient(http.GetClient());

        GetClientMetadataDocumentResult getDocumentResult = await sut.GetDocument(metadataUrl, 
            CancellationToken.None);

        getDocumentResult.TimeToLive.Should().BeNull();
        getDocumentResult.NoCache.Should().Be(true);
    }

    private static HttpMock SetupMock(Uri metadataUrl, string expectedDocument, string? cacheControl = null)
    {
        HttpMock http = new();
        var builder = http.ForGet(metadataUrl.ToString())
            .RespondsWithContent(HttpStatusCode.OK, expectedDocument);

        if (cacheControl != null)
        {
            builder.WithHeader("Cache-Control", cacheControl);
        }
        
        return http;
    }

    [Fact]
    public async Task GetDocument_when_called_and_operation_cancelled_should_throw_operation_cancelled_exception()
    {
        Uri metadataUrl = new("https://identityserver.com/clients/hrApp.json");
        CancellationTokenSource cts = new CancellationTokenSource();
        CancellationToken ct = cts.Token;
        
        const string expectedDocument = "{}";

        HttpMock http = new();
        http.ForGet(metadataUrl.ToString())
            .RespondsWithContent(HttpStatusCode.OK, expectedDocument)
            .After(TimeSpan.FromSeconds(1));
        
        var httpClient = http.GetClient();
        var sut = new ClientMetadataDocumentHttpClient(httpClient);

        cts.Cancel();
        Func<Task<GetClientMetadataDocumentResult>> act = () => sut.GetDocument(metadataUrl, ct);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
    
    [Fact]
    public async Task GetDocument_when_called_and_load_fails_should_throw_ClientMetadataDocumentGetException()
    {
        Uri metadataUrl = new("https://identityserver.com/clients/hrApp.json");
        CancellationTokenSource cts = new CancellationTokenSource();
        CancellationToken ct = cts.Token;
        
        HttpMock http = new HttpMock();

        http.ForGet(metadataUrl.ToString())
            .ThrowsException<HttpRequestException>();

        var httpClient = http.GetClient();
        var sut = new ClientMetadataDocumentHttpClient(httpClient);

        Func<Task<GetClientMetadataDocumentResult>> act = () => sut.GetDocument(metadataUrl, ct);

        await act.Should().ThrowAsync<ClientMetadataDocumentGetException>();
    }
}

