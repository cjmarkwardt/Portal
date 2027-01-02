namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// How values are written.
/// </summary>
internal static class Formats
{
    extension(DateTimeOffset time)
    {
        /// <summary>Gets the time as the viewer's clock says it.</summary>
        public string Shown
        {
            get
            {
                DateTimeOffset local = time.ToLocalTime();
                bool isNear = local.Year == DateTimeOffset.Now.Year || (local - DateTimeOffset.Now).Duration() < TimeSpan.FromDays(14);
                string format = local.Date == DateTimeOffset.Now.Date ? "HH:mm" : isNear ? "d MMM HH:mm" : "d MMM yyyy";
                return local.ToString(format, CultureInfo.InvariantCulture);
            }
        }

        /// <summary>Gets the whole time as the viewer's clock says it.</summary>
        public string Full => time.ToLocalTime().ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture);

        /// <summary>Returns how long ago the time was, or its date once that is weeks.</summary>
        /// <param name="now">The time it is.</param>
        /// <returns>The words.</returns>
        public string Ago(DateTimeOffset now)
            => (now - time) switch
            {
                { TotalMinutes: < 1 and > -1 } => "now",
                { TotalHours: < 1 and > 0 } past => $"{(int)past.TotalMinutes}m ago",
                { TotalDays: < 1 and > 0 } past => $"{(int)past.TotalHours}h ago",
                { TotalDays: < 14 and > 0 } past => $"{(int)past.TotalDays}d ago",
                _ => time.Shown,
            };
    }

    extension(DeployState state)
    {
        /// <summary>Gets what a release is said to be, of its deploy.</summary>
        public string Label => state switch
        {
            DeployState.Done => "Deployed",
            DeployState.Held or DeployState.Failed => "Not Deployed",
            _ => "Deploying",
        };

        /// <summary>Gets the style of the badge that says so.</summary>
        public string Style => state switch
        {
            DeployState.Done => "good",
            DeployState.Failed => "bad",
            DeployState.Held => "warn",
            _ => "accent",
        };
    }

    extension(UsageWindow window)
    {
        /// <summary>The percentage of the window that has passed at a time, or null when its end or length is unknown.</summary>
        /// <param name="now">The time.</param>
        /// <returns>From 0 to 100.</returns>
        public int? Passed(DateTimeOffset now)
            => window is { Resets: { } resets, Length: { Ticks: > 0 } length }
                ? (int)Math.Clamp(100 * (1 - ((resets - now) / length)), 0, 100)
                : null;

        /// <summary>Gets how long it is until the window resets, in as few characters as say it, or null when unknown.</summary>
        /// <param name="now">The time.</param>
        /// <returns>Such as <c>3d 4h</c>, <c>2h 10m</c> or <c>45m</c>.</returns>
        public string? Left(DateTimeOffset now)
        {
            if (window.Resets is not { } resets)
            {
                return null;
            }

            TimeSpan left = resets > now ? resets - now : TimeSpan.Zero;
            return left.TotalDays >= 1 ? $"{left.Days}d {left.Hours}h" : left.TotalHours >= 1 ? $"{left.Hours}h {left.Minutes}m" : $"{left.Minutes}m";
        }

        /// <summary>Says when the window resets and how far through it is at a time.</summary>
        /// <param name="now">The time.</param>
        /// <returns>The words, or null when its end is unknown.</returns>
        public string? Note(DateTimeOffset now)
            => window.Resets is not { } resets ? null
                : window.Passed(now) is { } passed ? $"Resets {resets.Shown} · {passed}% of time passed"
                : $"Resets {resets.Shown}";
    }

    extension(ImageEngineInfo engine)
    {
        /// <summary>Gets what keeps it from making images, or null for nothing.</summary>
        public string? Lack => engine.IsLocal ? engine.FastModel is null || engine.StrongModel is null ? "Models Missing" : null : engine.HasKey ? null : "Key Missing";

        /// <summary>Gets its models in words, or null for a local server that has none.</summary>
        public string? Models
            => engine is { IsLocal: true, FastModel: null, StrongModel: null } ? null
                : engine.FastModel == engine.StrongModel ? engine.FastModel?.AsImageModel ?? "Automatic"
                : $"Fast {engine.FastModel?.AsImageModel ?? engine.Unpicked} · Strong {engine.StrongModel?.AsImageModel ?? engine.Unpicked}";

        private string Unpicked => engine.IsLocal ? "Missing" : "Automatic";
    }

    extension(string model)
    {
        /// <summary>Gets an image model's name as OpenAI writes it, leaving any other as it is.</summary>
        public string AsImageModel
            => model.StartsWith("gpt-image-", StringComparison.Ordinal)
                ? "GPT Image " + Regex.Replace(model["gpt-image-".Length..], "-([a-z])", match => $" {match.Groups[1].Value.ToUpperInvariant()}")
                : model;
    }

    extension(EngineInfo engine)
    {
        /// <summary>Gets a value indicating whether it is limited in tokens rather than in shares of a subscription's windows.</summary>
        public bool CountsTokens => engine.UsesApiKey || engine.Provider == ProviderKind.Local;

        /// <summary>Gets what keeps it from working, or null for nothing.</summary>
        public string? Lack => engine.NeedsUpdate ? "Update Needed" : !engine.NeedsSignIn ? null : engine.UsesApiKey ? engine.Provider == ProviderKind.Copilot ? "Token Missing" : "Key Missing" : "Logged Out";

        /// <summary>Gets its limits in words, or null when it has none.</summary>
        public string? Limits
        {
            get
            {
                List<string> parts = [];
                if (engine.CountsTokens)
                {
                    if (engine.LimitTokens is { } tokens)
                    {
                        parts.Add($"Limit {tokens.ToString("N0", CultureInfo.InvariantCulture)}");
                    }

                    if (engine.SharedTokens is { } shared)
                    {
                        parts.Add($"Shared {shared.ToString("N0", CultureInfo.InvariantCulture)}");
                    }

                    if (parts.Count > 0)
                    {
                        parts = [$"{string.Join(" · ", parts)} tokens per {engine.LimitPeriodHours} h"];
                    }
                }
                else
                {
                    if (engine.LimitPercent is { } percent)
                    {
                        parts.Add(string.Create(CultureInfo.InvariantCulture, $"Limit {percent:0.#}%"));
                    }

                    if (engine.SharedPercent is { } share)
                    {
                        parts.Add(string.Create(CultureInfo.InvariantCulture, $"Shared {share:0.#}%"));
                    }
                }

                if (engine.MaxSessions is { } most)
                {
                    parts.Add(string.Create(CultureInfo.InvariantCulture, $"{most} at once"));
                }

                return parts.Count > 0 ? string.Join(" · ", parts) : null;
            }
        }
    }

    extension(long bytes)
    {
        /// <summary>Gets the size in words.</summary>
        public string Size
            => bytes switch
            {
                < 1024 => $"{bytes} B",
                < 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.#} KB"),
                < 1024L * 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0 / 1024:0.#} MB"),
                _ => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0 / 1024 / 1024:0.#} GB"),
            };
    }

    extension(string path)
    {
        /// <summary>Gets a value indicating whether the file is a markdown document.</summary>
        public bool IsMarkdown => path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase);

        /// <summary>Gets the language its code is colored as, by its name, or null where that tells none.</summary>
        public string? Language
        {
            get
            {
                string name = path[(path.LastIndexOf('/') + 1)..].ToLowerInvariant();
                return name switch
                {
                    "makefile" or "gnumakefile" => "makefile",
                    "dockerfile" or "containerfile" => "dockerfile",
                    "cmakelists.txt" => "cmake",
                    ".editorconfig" or ".gitconfig" or ".gitmodules" => "ini",
                    ".bashrc" or ".profile" or ".zshrc" => "bash",
                    _ => name[(name.LastIndexOf('.') + 1)..] switch
                    {
                        _ when !name.Contains('.', StringComparison.Ordinal) => null,
                        "cs" or "csx" => "csharp",
                        "js" or "mjs" or "cjs" or "jsx" => "javascript",
                        "ts" or "mts" or "cts" or "tsx" => "typescript",
                        "json" or "jsonc" or "webmanifest" => "json",
                        "html" or "htm" or "xml" or "svg" or "xaml" or "axaml" or "csproj" or "fsproj" or "vbproj" or "proj" or "props" or "targets" or "nuspec" or "config" or "resx" or "slnx" or "razor" or "cshtml" or "plist" => "xml",
                        "css" => "css",
                        "scss" => "scss",
                        "less" => "less",
                        "py" or "pyw" => "python",
                        "sh" or "bash" or "zsh" => "bash",
                        "ps1" or "psm1" or "psd1" => "powershell",
                        "bat" or "cmd" => "dos",
                        "yml" or "yaml" => "yaml",
                        "toml" or "ini" or "cfg" or "conf" or "env" or "service" or "socket" or "timer" or "desktop" => "ini",
                        "md" or "markdown" => "markdown",
                        "sql" => "sql",
                        "c" or "h" => "c",
                        "cpp" or "cc" or "cxx" or "hpp" or "hh" or "hxx" or "ino" => "cpp",
                        "java" => "java",
                        "kt" or "kts" => "kotlin",
                        "go" => "go",
                        "rs" => "rust",
                        "rb" => "ruby",
                        "php" => "php",
                        "swift" => "swift",
                        "m" or "mm" => "objectivec",
                        "lua" => "lua",
                        "r" => "r",
                        "pl" or "pm" => "perl",
                        "vb" => "vbnet",
                        "fs" or "fsi" or "fsx" => "fsharp",
                        "dart" => "dart",
                        "proto" => "protobuf",
                        "graphql" or "gql" => "graphql",
                        "cmake" => "cmake",
                        "diff" or "patch" => "diff",
                        _ => null,
                    },
                };
            }
        }

        /// <summary>Gets a value indicating whether the file is a picture, by its name.</summary>
        public bool IsPicture => new[] { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".ico", ".svg" }.Any(end => path.EndsWith(end, StringComparison.OrdinalIgnoreCase));
    }

    extension(FileContent content)
    {
        /// <summary>Gets a value indicating whether it can be seen both as it reads and as written: a document, or a picture that is text.</summary>
        public bool HasSource => content.Text is not null && (content.Path.IsMarkdown || content.ImageUrl is not null);
    }

    extension(ChangeState state)
    {
        /// <summary>Gets the style of the state's badge.</summary>
        public string Style
            => state switch
            {
                ChangeState.Working or ChangeState.Merging => "accent",
                ChangeState.Paused => "warn",
                ChangeState.Failed => "bad",
                ChangeState.Ready or ChangeState.Complete => "good",
                ChangeState.Merged or ChangeState.Released => "violet",
                _ => string.Empty,
            };

        /// <summary>Gets where changes in the state come in a list: what needs someone first, what is over last.</summary>
        public int Rank
            => state switch
            {
                ChangeState.Failed => 0,
                ChangeState.Paused => 1,
                ChangeState.Ready => 2,
                ChangeState.Complete => 3,
                ChangeState.Working => 4,
                ChangeState.Merging => 5,
                ChangeState.Report => 6,
                ChangeState.Open => 7,
                ChangeState.Merged => 8,
                ChangeState.Released => 9,
                _ => 10,
            };

        /// <summary>Gets a value indicating whether nothing more is done in the state.</summary>
        public bool IsOver => state is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled;
    }

    extension(CycleState state)
    {
        /// <summary>Gets the style of the state's badge.</summary>
        public string Style
            => state switch
            {
                CycleState.Running => "accent",
                CycleState.Waiting or CycleState.Paused => "warn",
                CycleState.Stopped => "bad",
                _ => "good",
            };

        /// <summary>Gets a value indicating whether it is resumed from there rather than paused.</summary>
        public bool CanResume => state is CycleState.Paused or CycleState.Stopped;
    }

    extension(CycleChangeStatus status)
    {
        /// <summary>Gets what the status is called.</summary>
        public string Shown
            => status switch
            {
                CycleChangeStatus.NeedsYou => "Needs You",
                CycleChangeStatus.Gone => "Cancelled",
                _ => status.ToString(),
            };

        /// <summary>Gets the class that colors it.</summary>
        public string Style
            => status switch
            {
                CycleChangeStatus.Working => "is-working",
                CycleChangeStatus.NeedsYou => "is-waiting",
                CycleChangeStatus.Stuck => "is-stuck",
                CycleChangeStatus.Merged => "is-merged",
                _ => "is-gone",
            };
    }

    extension(CycleSummary cycle)
    {
        /// <summary>Returns when a mission next picks, in words.</summary>
        /// <param name="now">The time it is.</param>
        /// <returns>The words, or null while it has no room to or is not active.</returns>
        public string? Picks(DateTimeOffset now)
            => cycle.IsPicking ? "Picking" : cycle.NextPick is not { } next ? null : next <= now ? "Picks Next" : $"Picks {next.Shown}";
    }

    extension(int minutes)
    {
        /// <summary>Gets a number of minutes in the unit that says it most simply, such as <c>2 hours</c> or <c>day</c>.</summary>
        public string Span
        {
            get
            {
                (int count, string unit) = minutes % 1440 == 0 ? (minutes / 1440, "day") : minutes % 60 == 0 ? (minutes / 60, "hour") : (minutes, "minute");
                return count == 1 ? unit : $"{count} {unit}s";
            }
        }
    }

    extension(ProductView product)
    {
        /// <summary>Gets the product as lists and dialogs name it.</summary>
        public ProductSummary Summary => new() { Id = product.Id, Name = product.Name, Address = product.Address, Kind = product.Kind, State = product.State, Lines = product.Lines };
    }

    extension(RunState state)
    {
        /// <summary>Gets the style of the state's badge.</summary>
        public string Style
            => state switch
            {
                RunState.Running => "accent",
                RunState.Failed => "bad",
                RunState.Succeeded => "good",
                _ => string.Empty,
            };
    }

    extension(Role role)
    {
        /// <summary>Gets what the role is called.</summary>
        public string Shown => role == Role.None ? "No Role" : role.ToString();
    }

    extension(Person person)
    {
        /// <summary>Gets the class that colors the name and picture by role, or null for one without a role.</summary>
        public string? RoleClass => person.Role == Role.None ? null : $"role-{person.Role.ToString().ToLowerInvariant()}";
    }

    extension(IReadOnlyList<string> can)
    {
        /// <summary>Returns whether the viewer may do something.</summary>
        /// <param name="key">The permission.</param>
        /// <returns>Whether it may.</returns>
        public bool May(string key)
            => can.Contains(key, StringComparer.Ordinal);
    }
}
