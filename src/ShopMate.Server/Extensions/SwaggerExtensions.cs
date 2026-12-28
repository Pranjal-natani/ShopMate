using System.Reflection;
using Microsoft.OpenApi;

namespace ShopMate.Server.Extensions;

public static class SwaggerExtensions
{
    private const string ApiVersion = "v1";
    private const string BearerSchemeName = "Bearer";

    public static IServiceCollection AddSwaggerDocumentation(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();

        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc(ApiVersion, new OpenApiInfo
            {
                Title = "ShopMate API",
                Version = ApiVersion,
                Description =
                    "Backend API for ShopMate, a single-shop credit and recovery management system. " +
                    "Manages customers, credit limits, products, credit sales, payments (FIFO allocation), " +
                    "customer ledgers, reports and notifications."
            });

            // Adds the "Authorize" button: paste the accessToken from POST /api/auth/login.
            options.AddSecurityDefinition(BearerSchemeName, new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Paste the accessToken returned by POST /api/auth/login (without the 'Bearer ' prefix)."
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(BearerSchemeName, document)] = []
            });

            IncludeXmlComments(options);
        });

        return services;
    }

    public static WebApplication UseSwaggerDocumentation(this WebApplication app)
    {
        app.UseSwagger();

        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint($"/swagger/{ApiVersion}/swagger.json", $"ShopMate API {ApiVersion}");
            options.DocumentTitle = "ShopMate API";
            options.DisplayRequestDuration();
        });

        return app;
    }

    // The endpoint descriptions come from the XML documentation file (GenerateDocumentationFile in the csproj).
    private static void IncludeXmlComments(Swashbuckle.AspNetCore.SwaggerGen.SwaggerGenOptions options)
    {
        var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
        var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);

        if (File.Exists(xmlPath))
        {
            options.IncludeXmlComments(xmlPath);
        }
    }
}
