using System;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Clients;
using Duende.IdentityModel;
using Duende.IdentityModel.Client;
using Duende.IdentityModel.OidcClient.DPoP;

namespace DPoPConsoleClientCredentialsFlow;

public class Program
{
    static string proofKey = JsonWebKeys.CreateRsaJson(); 
        
    public static async Task Main()
    {
        Console.Title = "Console Client Credentials Flow";

        var response = await RequestTokenAsync();
        response.Show();

        Console.ReadLine();
        await CallServiceAsync(response.AccessToken);
    }

    static async Task<TokenResponse> RequestTokenAsync()
    {
        var client = new HttpClient(
            new ProofTokenMessageHandler(
                new DefaultDPoPProofTokenFactory(proofKey),
                new HttpClientHandler()));

        var disco = await client.GetDiscoveryDocumentAsync(Constants.Authority);
        if (disco.IsError) throw new Exception(disco.Error);

        var response = await client.RequestClientCredentialsTokenAsync(new ClientCredentialsTokenRequest
        {
            Address = disco.TokenEndpoint,

            ClientId = "client",
            ClientSecret = "secret",
        });

        if (response.IsError) throw new Exception(response.Error);
        return response;
    }

    static async Task CallServiceAsync(string token)
    {
        var baseAddress = Constants.SampleApi;
            
        var client = new HttpClient(
            new ProofTokenMessageHandler(
                new DefaultDPoPProofTokenFactory(proofKey),
                new HttpClientHandler()))
        {
            BaseAddress = new Uri(baseAddress)
        };

        client.SetToken(OidcConstants.AuthenticationSchemes.AuthorizationHeaderDPoP, token);
        var response = await client.GetStringAsync("identity");

        "\n\nService claims:".ColoredWriteLine(ConsoleColor.Green);;
        Console.WriteLine(JsonArray.Parse(response));
    }
}