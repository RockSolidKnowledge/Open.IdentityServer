using Duende.IdentityModel.OidcClient.DPoP;

namespace DPoPMvcCode;

public static class ProofKeyStore
{
    public static string ProofKey = JsonWebKeys.CreateECDsaJson();
}