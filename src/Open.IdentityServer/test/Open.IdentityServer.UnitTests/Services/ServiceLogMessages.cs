using Microsoft.Extensions.Logging;

namespace Open.IdentityServer.UnitTests.Services;

internal static partial class Log
{
    [LoggerMessage(LogLevel.Debug, EventName = nameof(StartDPoPProofTokenValidation), Message = "Starting DPoP proof token validation")]
    internal static partial void StartDPoPProofTokenValidation(this ILogger logger);
    
    [LoggerMessage(LogLevel.Debug, EventName = nameof(FinishingDPoPProofTokenValidation), Message = "Finishing DPoP proof token validation")]
    internal static partial void FinishingDPoPProofTokenValidation(this ILogger logger);
}