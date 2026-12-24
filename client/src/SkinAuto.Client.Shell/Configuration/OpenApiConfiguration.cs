#if DEBUG
using Microsoft.OpenApi;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;

namespace SkinAuto.Client.Shell.Configuration;

// Debug only: the spec feeds the frontend's generated hooks (see FrontendApiSpecTests) and no shipped build serves it.
internal static class OpenApiConfiguration
{
    public static IServiceCollection AddClientOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            // The port is new every launch and the title is the host's process name; either would make the committed
            // spec differ on every run. (Its order is fixed by MapEndpoints.)
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = "SkinAuto local API";
                document.Servers = [];
                return Task.CompletedTask;
            });

            // The web JSON defaults also read a number sent as a string, so the schema allows both. Nothing here sends
            // one, and a generated `number | string` would have every caller narrow a value that is always a number.
            options.AddSchemaTransformer((schema, _, _) =>
            {
                if (schema.Type is { } type && type.HasFlag(JsonSchemaType.String)
                    && (type.HasFlag(JsonSchemaType.Number) || type.HasFlag(JsonSchemaType.Integer)))
                {
                    schema.Type = type & ~JsonSchemaType.String;
                    schema.Pattern = null;
                }

                return Task.CompletedTask;
            });

            // The serializer writes every property, null or not, so a response has no optional fields - only nullable
            // ones. Left optional, each would reach TypeScript as `T | null | undefined` for a value that is never absent.
            options.AddSchemaTransformer((schema, context, _) =>
            {
                if (context.JsonPropertyInfo is null && context.JsonTypeInfo.Type.Name.EndsWith("Response", StringComparison.Ordinal)
                    && schema.Properties is { Count: > 0 } properties)
                {
                    schema.Required = new HashSet<string>(properties.Keys);
                }

                return Task.CompletedTask;
            });

            // A response field that is one of a few words is a string in C# and a union in TypeScript; the attribute
            // is what carries the words across, since nothing else in the type says which they are.
            options.AddSchemaTransformer((schema, context, _) =>
            {
                if (context.JsonPropertyInfo?.AttributeProvider?.GetCustomAttributes(typeof(AllowedValuesAttribute), false)
                    is [AllowedValuesAttribute allowed])
                {
                    schema.Enum = [.. allowed.Values.Select(v => JsonValue.Create(v)!).Cast<JsonNode>()];
                }

                return Task.CompletedTask;
            });
        });
}
#endif