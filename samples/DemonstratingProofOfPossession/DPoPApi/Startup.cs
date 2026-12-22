using Clients;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Dpop;

namespace DPoPApi;

public class Startup
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddControllers();
        services.AddCors();
        services.AddAuthorization();

        services.AddSingleton<DpopProofValidator>();
        services.AddSingleton<IJtiReplayCache, InMemoryDpopReplayCache>();
        services.AddScoped<DpopJwtBearerEvents>();

        // this API will accept any access token from the authority
        services.AddAuthentication("token")
            .AddJwtBearer("token", options =>
            {
                options.Authority = Constants.Authority;
                options.TokenValidationParameters.ValidateAudience = false;
                options.TokenValidationParameters.ValidTypes = ["at+jwt"];

                options.Challenge = "DPoP";
                options.IncludeErrorDetails = false;
                options.EventsType = typeof(DpopJwtBearerEvents);
            });
    }

    public void Configure(IApplicationBuilder app)
    {
        app.UseCors(policy =>
        {
            policy.WithOrigins("https://localhost:44300");

            policy.AllowAnyHeader();
            policy.AllowAnyMethod();
            policy.WithExposedHeaders("WWW-Authenticate");
        });

        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();

        app.UseEndpoints(endpoints =>
        {
            endpoints.MapControllers().RequireAuthorization();
        });
    }
}