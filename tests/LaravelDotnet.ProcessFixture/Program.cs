using System.Diagnostics;
using System.Reflection;
Console.OutputEncoding = new System.Text.UTF8Encoding(false);

switch (args[0])
{
    case "echo":
        Console.Write(args[1]); Console.Error.Write(args[2]); return int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture);
    case "sleep":
        Console.WriteLine("ready:" + Environment.ProcessId); await Task.Delay(TimeSpan.FromMinutes(5)); return 0;
    case "flood":
        for (var index = 0; index < 32; index++) { Console.Write(new string('x', 8192)); Console.Error.Write(new string('y', 8192)); }
        return 0;
    case "tree":
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
        foreach (var value in new[] { "exec", "--runtimeconfig", args[1], Assembly.GetExecutingAssembly().Location, "sleep" }) start.ArgumentList.Add(value);
        using (var child = Process.Start(start) ?? throw new Exception("Could not start the process-tree fixture."))
        {
            Console.WriteLine("tree:" + Environment.ProcessId + ":" + child.Id);
            await child.WaitForExitAsync(); return child.ExitCode;
        }
    default: throw new InvalidOperationException("Unknown process fixture mode.");
}

namespace LaravelDotnet.ProcessFixture { public static class ProcessFixtureMarker { } }
