namespace CloudFileManage;

/// <summary>
/// A parsed command line: positional arguments, plus options written <c>--name</c> or <c>--name=value</c>.
/// </summary>
public sealed class CommandLine
{
    private readonly Dictionary<string, string?> options = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);

    public CommandLine(IEnumerable<string> args)
    {
        foreach (var arg in args)
        {
            if (arg.StartsWith("--", StringComparison.Ordinal) && arg.Length > 2)
            {
                var equals = arg.IndexOf('=');
                if (equals < 0)
                {
                    options[arg[2..]] = null;
                }
                else
                {
                    options[arg[2..equals]] = arg[(equals + 1)..];
                }
            }
            else
            {
                Positional.Add(arg);
            }
        }
    }

    public List<string> Positional { get; } = [];

    public bool Flag(string name)
    {
        used.Add(name);
        return options.ContainsKey(name);
    }

    public string? Value(string name)
    {
        used.Add(name);
        return options.TryGetValue(name, out var value) ? value : null;
    }

    /// <summary>Options given on the command line that the command never asked about.</summary>
    public IEnumerable<string> Unknown => options.Keys.Where(k => !used.Contains(k));
}
