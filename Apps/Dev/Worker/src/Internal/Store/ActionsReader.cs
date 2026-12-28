namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Reads the actions a product's files define, from the <c>actions.json</c> at their root.
/// </summary>
internal interface IActionsReader
{
    /// <summary>Reads the content of a file of actions.</summary>
    /// <param name="text">The content.</param>
    /// <returns>The actions, or what is wrong with it.</returns>
    ActionsFile Parse(string text);

    /// <summary>Reads the actions of a product's files in a folder.</summary>
    /// <param name="machine">The computer the folder is on.</param>
    /// <param name="folder">The root of the product's files.</param>
    /// <param name="cancellation">Cancels the reading.</param>
    /// <returns>The actions, none when there is no file.</returns>
    Task<ActionsFile> Read(IMachine machine, string folder, CancellationToken cancellation = default);

    /// <summary>Reads the actions of a commit.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="cancellation">Cancels the reading.</param>
    /// <returns>The actions, none when there is no file.</returns>
    Task<ActionsFile> Read(SuiteSpace space, string productId, string commit, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
internal sealed class ActionsReader(IGit git) : IActionsReader
{
    private readonly string name = "actions.json";

    private readonly int limit = 100_000;

    private readonly string[] special = ["Setup", "Check", "Publish"];

    /// <inheritdoc />
    public ActionsFile Parse(string text)
    {
        if (text.Length > limit)
        {
            return Wrong("It is too large.");
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(text.TrimStart('\uFEFF'));
            Dictionary<string, JsonElement> root = Properties(document.RootElement, "The file", "$schema", "setup", "check", "publish", "actions");
            List<ActionEntry> actions = [];

            if (root.TryGetValue("actions", out JsonElement list))
            {
                if (list.ValueKind != JsonValueKind.Array)
                {
                    throw new FormatException("\"actions\" is not a list.");
                }

                foreach (JsonElement item in list.EnumerateArray())
                {
                    ActionEntry entry = Entry(item);

                    if (actions.Any(other => other.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase)))
                    {
                        throw new FormatException($"Two actions are named {entry.Name}.");
                    }

                    actions.Add(entry);
                }
            }

            return new() { Setup = Special(root, "setup"), Check = Special(root, "check"), Publish = Special(root, "publish"), Actions = actions };
        }
        catch (JsonException exception)
        {
            return Wrong($"It is not valid JSON, at line {(exception.LineNumber ?? 0) + 1}.");
        }
        catch (FormatException exception)
        {
            return Wrong(exception.Message);
        }
        catch (InvalidOperationException)
        {
            return Wrong("It has a string that is not valid text.");
        }
    }

    /// <inheritdoc />
    public async Task<ActionsFile> Read(IMachine machine, string folder, CancellationToken cancellation = default)
    {
        // Only a bounded part is read: whatever is run in an environment may have written anything here.
        CommandResult content = await machine.Run(new MachineCommand { Arguments = ["sh", "-c", "[ -f \"$1\" ] && head -c \"$2\" \"$1\"", "sh", $"{folder}/{name}", $"{limit + 1}"] }, cancellation);
        return content.IsSuccess ? Parse(content.Output) : new();
    }

    /// <inheritdoc />
    public async Task<ActionsFile> Read(SuiteSpace space, string productId, string commit, CancellationToken cancellation = default)
    {
        string directory = space.Repository(productId);
        string source = $"{commit}:{name}";
        CommandResult size = await git.Try(space, new GitCall { Directory = directory, Arguments = ["cat-file", "-s", source] }, cancellation);

        if (!size.IsSuccess)
        {
            return new();
        }

        return long.Parse(size.Output.Trim(), CultureInfo.InvariantCulture) > limit
            ? Wrong("It is too large.")
            : Parse(await git.Run(space, new GitCall { Directory = directory, Arguments = ["cat-file", "blob", source] }, cancellation));
    }

    private ActionsFile Wrong(string problem)
        => new() { Problem = problem };

    private Dictionary<string, JsonElement> Properties(JsonElement element, string what, params ReadOnlySpan<string> allowed)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException($"{what} is not an object.");
        }

        Dictionary<string, JsonElement> properties = new(StringComparer.Ordinal);

        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name))
            {
                throw new FormatException($"{what} has an unknown property, \"{property.Name}\".");
            }

            if (!properties.TryAdd(property.Name, property.Value))
            {
                throw new FormatException($"{what} has \"{property.Name}\" twice.");
            }
        }

        return properties;
    }

    private string? Special(Dictionary<string, JsonElement> root, string key)
        => root.TryGetValue(key, out JsonElement element) ? Script(Properties(element, $"\"{key}\"", "script"), $"\"{key}\"") : null;

    private ActionEntry Entry(JsonElement element)
    {
        Dictionary<string, JsonElement> properties = Properties(element, "An action", "name", "script", "server");
        string title = properties.TryGetValue("name", out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : "";

        if (title.Length is 0 or > 60)
        {
            throw new FormatException("Every action needs a \"name\" of up to 60 characters.");
        }

        if (special.Contains(title, StringComparer.OrdinalIgnoreCase))
        {
            throw new FormatException($"An action cannot be named {title}, which is a special action.");
        }

        if (!properties.TryGetValue("server", out JsonElement server) || server.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new FormatException($"The action {title} needs \"server\", true or false.");
        }

        return new() { Name = title, Script = Script(properties, $"The action {title}"), IsRemote = server.GetBoolean() };
    }

    private string Script(Dictionary<string, JsonElement> properties, string what)
    {
        string path = properties.TryGetValue("script", out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
        bool isInside = path.Length is > 0 and < 1000 && !path.Contains('\\') && !path.Contains('\0')
            && path.Split('/').All(part => part is not ("" or "." or "..") && !part.Equals(".git", StringComparison.OrdinalIgnoreCase));

        return isInside && path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            ? path
            : throw new FormatException($"{what} needs a \"script\", the path of a .cs file from the root of the product's files.");
    }
}
