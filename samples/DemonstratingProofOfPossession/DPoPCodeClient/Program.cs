using System;
using System.Net.Http;
using System.Net.Http.Headers;
using ConsoleClientWithBrowser;
using Duende.IdentityModel.OidcClient;
using Duende.IdentityModel.OidcClient.DPoP;

var browser = new SystemBrowser(5002);

var proofKey = JsonWebKeys.CreateECDsaJson();

var options = new OidcClientOptions
{
    Authority = "https://localhost:5001",
    ClientId = "console.pkce",
    RedirectUri = $"http://localhost:{browser.Port}",
    Scope = "openid profile api1",
    Browser = browser
};

options.ConfigureDPoP(proofKey);

var oidcClient = new OidcClient(options);
var result = await oidcClient.LoginAsync();

if (result.IsError)
{
    Console.WriteLine(result.Error);
    return;
}

using var apiClient = new HttpClient(
    new ProofTokenMessageHandler(
        new DefaultDPoPProofTokenFactory(proofKey),
        new HttpClientHandler()));

using var request = new HttpRequestMessage(
    HttpMethod.Get, "https://localhost:5005/identity");

request.Headers.Authorization =
    new AuthenticationHeaderValue("DPoP", result.AccessToken);

using var response = await apiClient.SendAsync(request);
response.EnsureSuccessStatusCode();
Console.WriteLine(await response.Content.ReadAsStringAsync());