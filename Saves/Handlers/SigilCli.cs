using Newtonsoft.Json.Linq;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

namespace RomM.Saves.Handlers
{
    /// <summary>Small, bounded process wrapper for the bundled x64 sigil CLI.</summary>
    internal static class SigilCli
    {
        public static string ExecutablePath => Path.Combine(
            Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "",
            "sigil", "sigil.exe");

        public static JObject Run(string[] arguments, CancellationToken cancellationToken)
        {
            var start = new ProcessStartInfo
            {
                FileName = ExecutablePath,
                Arguments = string.Join(" ", arguments),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(ExecutablePath),
            };

            using (var process = new Process { StartInfo = start })
            {
                var stdout = new StringBuilder();
                var stderr = new StringBuilder();
                var outputLock = new object();
                process.OutputDataReceived += (sender, e) => { if (e.Data != null) lock (outputLock) stdout.AppendLine(e.Data); };
                process.ErrorDataReceived += (sender, e) => { if (e.Data != null) lock (outputLock) stderr.AppendLine(e.Data); };

                if (!process.Start())
                    throw new InvalidOperationException("Could not start the bundled sigil executable.");

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                var deadline = DateTime.UtcNow.AddSeconds(60);
                while (!process.WaitForExit(200))
                {
                    if (cancellationToken.IsCancellationRequested || DateTime.UtcNow >= deadline)
                    {
                        try { process.Kill(); } catch (InvalidOperationException) { }
                        cancellationToken.ThrowIfCancellationRequested();
                        throw new TimeoutException("sigil did not finish within 60 seconds.");
                    }
                }
                process.WaitForExit();

                string output;
                string error;
                lock (outputLock)
                {
                    output = stdout.ToString().Trim();
                    error = stderr.ToString().Trim();
                }
                if (process.ExitCode != 0)
                    throw new InvalidOperationException("sigil failed: " + (output.Length > 0 ? output : error));

                try
                {
                    return JObject.Parse(output);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("sigil returned invalid JSON: " + output, ex);
                }
            }
        }

        public static string Quote(string value)
        {
            value = value ?? "";
            var result = new StringBuilder("\"");
            var backslashes = 0;
            foreach (var character in value)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (character == '"')
                {
                    result.Append('\\', backslashes * 2 + 1);
                    result.Append('"');
                    backslashes = 0;
                    continue;
                }

                result.Append('\\', backslashes);
                result.Append(character);
                backslashes = 0;
            }

            result.Append('\\', backslashes * 2);
            result.Append('"');
            return result.ToString();
        }
    }
}
