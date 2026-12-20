using System.Reflection;
using Microsoft.OpenApi;

namespace ShopMate.Server.Extensions;

public static class SwaggerExtensions
{
    private const string ApiVersion = "v1";

    /// <summary>
    /// Registers the services that generate the OpenAPI document (the machine-readable API description).
    /// </summary>
    public static IServiceCollection AddSwaggerDocumentation(this IServiceCollection services)
    {
        // Lets Swagger discover the controller endpoints.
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

            IncludeXmlComments(options);
        });

        return services;
    }

    /// <summary>
    /// Adds the middleware that serves the OpenAPI document and the Swagger UI page.
    /// </summary>
    public static WebApplication UseSwaggerDocumentation(this WebApplication app)
    {
        // Serves the JSON document at /swagger/v1/swagger.json
        app.UseSwagger();

        // Serves the interactive page at /swagger
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint($"/swagger/{ApiVersion}/swagger.json", $"ShopMate API {ApiVersion}");
            options.DocumentTitle = "ShopMate API";
            options.DisplayRequestDuration();
        });

        return app;
    }

    // Reads the /// comments from the XML file the compiler generates (see GenerateDocumentationFile
    // in ShopMate.Server.csproj) and shows them as endpoint descriptions in Swagger.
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
