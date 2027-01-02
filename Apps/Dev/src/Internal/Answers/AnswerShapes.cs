namespace Markwardt.Portal.Dev;

/// <summary>
/// Has the AI answer in the shape of a type, and reads such answers.
/// </summary>
internal static class AnswerShapes
{
    private static readonly JsonSerializerOptions options = new(DevJson.Options) { TypeInfoResolver = new DefaultJsonTypeInfoResolver(), RespectNullableAnnotations = true };

    private static readonly JsonSchemaExporterOptions exporting = new()
    {
        TreatNullObliviousAsNonNullable = true,
        TransformSchemaNode = (context, schema) =>
        {
            ICustomAttributeProvider? described = context.PropertyInfo is { } property ? property.AttributeProvider : context.TypeInfo.Type;
            if (schema is JsonObject node && described?.GetCustomAttributes(typeof(DescriptionAttribute), true).OfType<DescriptionAttribute>().FirstOrDefault() is { } description)
            {
                node.Insert(0, "description", description.Description);
            }

            return schema;
        },
    };

    extension(AnswerShape)
    {
        /// <summary>Gets the shape of a type, which says what belongs in each property with a <see cref="DescriptionAttribute" />.</summary>
        /// <typeparam name="T">The type.</typeparam>
        /// <param name="allowed">The only values that texts may have, by the path of the property.</param>
        /// <returns>The shape.</returns>
        public static AnswerShape Of<T>(IReadOnlyDictionary<string, IReadOnlyList<string>>? allowed = null)
            => new() { Schema = JsonSerializer.SerializeToElement(options.GetJsonSchemaAsNode(typeof(T), exporting)), Allowed = allowed ?? new Dictionary<string, IReadOnlyList<string>>() };

        /// <summary>Reads an answer given in the shape of a type.</summary>
        /// <typeparam name="T">The type.</typeparam>
        /// <param name="text">The answer.</param>
        /// <returns>It, or null when it has another shape, as from a runner of a version that asks for none.</returns>
        public static T? Read<T>(string? text)
            where T : class
        {
            try
            {
                return string.IsNullOrWhiteSpace(text) ? null : JsonSerializer.Deserialize<T>(text, options);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
