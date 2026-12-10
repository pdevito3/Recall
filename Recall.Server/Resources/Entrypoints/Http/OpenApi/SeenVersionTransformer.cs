namespace Recall.Server.Resources.Entrypoints.Http.OpenApi;

using System.Globalization;
using Domain;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

/// <summary>Types a <see cref="SeenVersion"/> as the <c>uint</c> that <see cref="SeenVersionConverter"/> writes. The generator knows no type for a type with its own converter.</summary>
public sealed class SeenVersionTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        if (context.JsonTypeInfo.Type != typeof(SeenVersion))
            return Task.CompletedTask;

        schema.Type = JsonSchemaType.Integer;
        schema.Minimum = uint.MinValue.ToString(CultureInfo.InvariantCulture);
        schema.Maximum = uint.MaxValue.ToString(CultureInfo.InvariantCulture);

        return Task.CompletedTask;
    }
}
