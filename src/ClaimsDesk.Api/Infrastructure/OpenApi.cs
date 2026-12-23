using System.Text;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace ClaimsDesk.Api.Infrastructure;

public static class OpenApi
{
    public const string DocumentName = "v1";

    public static void Configure(OpenApiOptions options)
    {
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Info = new OpenApiInfo { Title = "ClaimsDesk API", Version = "1.0" };
            document.Servers = [];
            return Task.CompletedTask;
        });
        options.AddSchemaTransformer((schema, context, _) =>
        {
            var type = context.JsonTypeInfo.Type;
            if (type == typeof(decimal) || type == typeof(decimal?))
            {
                schema.Type = type == typeof(decimal?)
                    ? JsonSchemaType.String | JsonSchemaType.Null
                    : JsonSchemaType.String;
                schema.Format = null;
                schema.Pattern = @"^\d{1,10}\.\d{2}$";
                schema.Description = "US dollars as text, such as \"1250.00\".";
            }

            return Task.CompletedTask;
        });
    }

    /// <summary>Writes the document to a file, so CI can tell when it or the frontend types are stale.</summary>
    public static async Task WriteAsync(IServiceProvider services, string path, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider.GetRequiredKeyedService<IOpenApiDocumentProvider>(DocumentName);
        var document = await provider.GetOpenApiDocumentAsync(cancellationToken);
        var json = await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, cancellationToken);
        await File.WriteAllTextAsync(path, json.ReplaceLineEndings("\n") + "\n", new UTF8Encoding(false), cancellationToken);
    }
}
