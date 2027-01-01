using System.Text;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    private string CompletionExecutable => ConsoleCommandLine.Tokenize(Invocation).LastOrDefault() ?? Invocation;
    public string Shell { get; set; } = Environment.GetEnvironmentVariable("SHELL") ?? "";
    private string DetectedShell => Path.GetFileName(Shell);
    private string CompletionHelp()
    {
        var shell = DetectedShell;
        var name = Path.GetFileName(CompletionExecutable);
        var fullCommand = File.Exists(CompletionExecutable) ? Path.GetFullPath(CompletionExecutable) : CompletionExecutable;
        var (rcFile, completionFile) = shell switch
        {
            "fish" => ("~/.config/fish/config.fish", "/etc/fish/completions/" + name + ".fish"),
            "zsh" => ("~/.zshrc", "$fpath[1]/_" + name),
            _ => ("~/.bashrc", "/etc/bash_completion.d/" + name)
        };
        return $"""
            The <info>%command.name%</> command dumps the shell completion script required
            to use shell autocompletion (currently, bash, fish, zsh completion are supported).

            <comment>Static installation
            -------------------</>

            Dump the script to a global completion file and restart your shell:

                <info>%command.invocation% {shell} | sudo tee {completionFile}</>

            Or dump the script to a local file and source it:

                <info>%command.invocation% {shell} > completion.sh</>

                <comment># source the file whenever you use the project</>
                <info>source completion.sh</>

                <comment># or add this line at the end of your "{rcFile}" file:</>
                <info>source /path/to/completion.sh</>

            <comment>Dynamic installation
            --------------------</>

            Add this to the end of your shell configuration file (e.g. <info>"{rcFile}"</>):

                <info>eval "$({fullCommand} completion {shell})"</>
            """;
    }

    private async ValueTask<int> DumpCompletionAsync(string? shell, bool debug, TextWriter output, CancellationToken cancellationToken)
    {
        var name = Path.GetFileName(CompletionExecutable);
        if (debug)
        {
            await TailCompletionLogAsync(Path.Combine(Path.GetTempPath(), "sf_" + name + ".log"), output, cancellationToken).ConfigureAwait(false);
            return 0;
        }
        shell ??= DetectedShell;
        if (shell is not ("bash" or "fish" or "zsh"))
        {
            await output.WriteLineAsync(shell.Length > 0
                ? $"Detected shell \"{shell}\", which is not supported by Symfony shell completion (supported shells: \"bash\", \"fish\", \"zsh\")."
                : "Shell not detected, Symfony shell completion only supports \"bash\", \"fish\", \"zsh\").").ConfigureAwait(false);
            return 2;
        }
        await using var stream = typeof(ConsoleApplication).Assembly.GetManifestResourceStream("LaravelDotnet.ConsoleSupport.completion." + shell)
            ?? throw new InvalidOperationException("The embedded completion script is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var script = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        await output.WriteAsync(script.Replace("{{ COMMAND_NAME }}", name, StringComparison.Ordinal).Replace("{{ VERSION }}", "2", StringComparison.Ordinal)).ConfigureAwait(false);
        return 0;
    }

    private static async Task TailCompletionLogAsync(string path, TextWriter output, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous);
        var length = stream.Length; var position = length; var lines = 0; var buffer = new byte[4096]; var start = 0L;
        while (position > 0 && lines <= 10)
        {
            var count = (int)Math.Min(buffer.Length, position); position -= count; stream.Position = position;
            await stream.ReadExactlyAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
            for (var index = count - 1; index >= 0; index--)
                if (buffer[index] == '\n' && position + index != length - 1 && ++lines == 10) { start = position + index + 1; break; }
            if (lines == 10) break;
        }
        stream.Position = start;
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var characters = new char[4096];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = await reader.ReadAsync(characters.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (count > 0) { await output.WriteAsync(characters.AsMemory(0, count), cancellationToken).ConfigureAwait(false); await output.FlushAsync(cancellationToken).ConfigureAwait(false); }
            else
            {
                if (stream.Length < stream.Position) { stream.Position = 0; reader.DiscardBufferedData(); }
                await Task.Delay(100, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
