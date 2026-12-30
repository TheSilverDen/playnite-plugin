using Newtonsoft.Json.Linq;
using RomM.Saves.Handlers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace RomM.Saves
{
    /// <summary>
    /// A sigil-collected save unit. The unit is generated once per sync and cached so negotiate's
    /// hash, size and the later upload all describe the same bytes.
    /// </summary>
    internal sealed class SigilCliSaveTarget : SaveTarget
    {
        private readonly SaveTargetRequest _request;
        private readonly string _workDirectory;
        private bool _collected;
        private string _unitPath;
        private string _fileName;
        private string _contentHash;
        private string _restoreN64GoodName;
        private long _size;
        private DateTime _updatedAtUtc;
        private bool _exists;

        public SigilCliSaveTarget(SaveTargetRequest request)
        {
            _request = request;
            _workDirectory = Path.Combine(Path.GetTempPath(), "RomM-Sigil", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_workDirectory);
            if (string.Equals(_request.SigilLayout, "mupen64plus_standalone", StringComparison.OrdinalIgnoreCase))
                _restoreN64GoodName = ReadMupen64PlusGoodName();
        }

        public override string EmulatorTag => "sigil";
        public override string ChannelCore => CoreForLayout(_request.SigilLayout);
        public override string StateDirectory => _request.SigilSaveRoot;
        public override string RestoreHint => _restoreN64GoodName;
        public override string Slot => "autosave";
        public override bool Exists { get { Collect(); return _exists; } }
        public override string FileName { get { Collect(); return _fileName; } }
        public override DateTime UpdatedAtUtc { get { Collect(); return _updatedAtUtc; } }
        public override long SizeBytes { get { Collect(); return _size; } }
        public override string ContentHash() { Collect(); return _contentHash; }

        public override PreparedUpload PrepareUpload()
        {
            Collect();
            return _exists ? new PreparedUpload(_unitPath, _fileName, isTemporary: false) : null;
        }

        public override void ApplyDownload(byte[] payload, DateTime? serverUpdatedAtUtc, string serverFileName = null,
            string restoreHint = null)
        {
            Collect();
            BackupCurrentUnit();

            // A standalone Mupen64Plus save can be named only when its file already exists or
            // sigil knows the ROM's Mupen64Plus database GoodName. Reuse the saved hint when the
            // local file is gone and the emulator's database was not available.
            if (string.Equals(_request.SigilLayout, "mupen64plus_standalone", StringComparison.OrdinalIgnoreCase))
                _restoreN64GoodName = restoreHint ?? Mupen64PlusGoodNameFromArtifact(serverFileName) ?? _restoreN64GoodName;

            var incoming = Path.Combine(_workDirectory, "downloaded-unit");
            File.WriteAllBytes(incoming, payload ?? new byte[0]);

            var arguments = BaseArguments("restore");
            arguments.Add("--unit=" + SigilCli.Quote(incoming));
            arguments.Add("--unit-name=" + SigilCli.Quote(string.IsNullOrWhiteSpace(serverFileName) ? _fileName : serverFileName));
            arguments.Add("--overwrite-local");
            SigilCli.Run(arguments.ToArray(), _request.CancellationToken);

            _collected = false;
        }

        public override void Dispose()
        {
            try
            {
                if (Directory.Exists(_workDirectory))
                    Directory.Delete(_workDirectory, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void Collect()
        {
            if (_collected)
                return;

            _unitPath = Path.Combine(_workDirectory, "save-unit");
            var arguments = BaseArguments("collect");
            arguments.Add("--unit-out=" + SigilCli.Quote(_unitPath));
            var response = SigilCli.Run(arguments.ToArray(), _request.CancellationToken);
            _contentHash = response["content_hash"]?.Value<string>() ?? "";
            _fileName = response["artifact"]?.Value<string>() ?? Path.GetFileNameWithoutExtension(_request.ContentPath) + ".save";
            _exists = response["unit"]?.Type != JTokenType.Null && File.Exists(_unitPath);
            _size = _exists ? new FileInfo(_unitPath).Length : 0;
            _updatedAtUtc = FindLatestMemberWriteTime();
            _collected = true;
        }

        private DateTime FindLatestMemberWriteTime()
        {
            var arguments = BaseArguments("resolve");
            arguments.Add("--hash");
            var response = SigilCli.Run(arguments.ToArray(), _request.CancellationToken);
            var members = response["unit"]?["members"] as JArray;
            if (members == null)
                return DateTime.MinValue;

            if (string.Equals(_request.SigilLayout, "mupen64plus_standalone", StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrWhiteSpace(_restoreN64GoodName))
            {
                foreach (var member in members)
                {
                    _restoreN64GoodName = Mupen64PlusGoodNameFromArtifact(member["path"]?.Value<string>());
                    if (!string.IsNullOrWhiteSpace(_restoreN64GoodName)) break;
                }
            }

            return members
                .Select(m => m["path"]?.Value<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => Path.Combine(_request.SigilSaveRoot, p.Replace('/', Path.DirectorySeparatorChar)))
                .Where(File.Exists)
                .Select(File.GetLastWriteTimeUtc)
                .DefaultIfEmpty(DateTime.MinValue)
                .Max();
        }

        private string ReadMupen64PlusGoodName()
        {
            try
            {
                var args = new System.Collections.Generic.List<string>
                {
                    "identify",
                    "--rom=" + SigilCli.Quote(_request.ContentPath),
                };
                if (!string.IsNullOrWhiteSpace(_request.SigilPlatform))
                    args.Add("--platform=" + SigilCli.Quote(_request.SigilPlatform));

                var identified = SigilCli.Run(args.ToArray(), _request.CancellationToken);
                var md5 = identified["result"]?["n64_md5"]?.Value<string>();
                if (string.IsNullOrWhiteSpace(md5)) return null;

                var install = _request.EmulatorInstallDir;
                if (string.IsNullOrWhiteSpace(install)) return null;
                var databasePaths = new[]
                {
                    Path.Combine(install, "Data", "mupen64plus.ini"),
                    Path.Combine(install, "mupen64plus.ini"),
                };
                foreach (var databasePath in databasePaths)
                {
                    if (!File.Exists(databasePath)) continue;
                    var goodName = ReadGoodNameFromDatabase(File.ReadAllLines(databasePath), md5);
                    if (!string.IsNullOrWhiteSpace(goodName)) return goodName;
                }
            }
            catch (Exception ex)
            {
                _request.Logger?.Warn($"[SaveSync] Could not read Mupen64Plus ROM database for N64 restore naming: {ex.Message}");
            }
            return null;
        }

        internal static string ReadGoodNameFromDatabase(IEnumerable<string> lines, string md5)
        {
            if (lines == null || string.IsNullOrWhiteSpace(md5)) return null;
            var inRomSection = false;
            foreach (var rawLine in lines)
            {
                var line = (rawLine ?? string.Empty).Trim();
                if (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal) || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                {
                    inRomSection = string.Equals(line.Substring(1, line.Length - 2).Trim(), md5,
                        StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inRomSection) continue;

                var separator = line.IndexOf('=');
                if (separator <= 0 || !string.Equals(line.Substring(0, separator).Trim(), "GoodName",
                        StringComparison.OrdinalIgnoreCase))
                    continue;
                return line.Substring(separator + 1).Trim();
            }
            return null;
        }

        private void BackupCurrentUnit()
        {
            if (!_exists || !File.Exists(_unitPath) || string.IsNullOrWhiteSpace(_request.BackupDirectory))
                return;

            Directory.CreateDirectory(_request.BackupDirectory);
            var safeName = string.Join("_", Path.GetFileName(_fileName).Split(Path.GetInvalidFileNameChars()));
            var backup = Path.Combine(_request.BackupDirectory,
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture) + "-" + safeName);
            File.Copy(_unitPath, backup, overwrite: false);

            foreach (var oldBackup in new DirectoryInfo(_request.BackupDirectory).GetFiles()
                         .OrderByDescending(f => f.Name, StringComparer.Ordinal).Skip(5))
            {
                try { oldBackup.Delete(); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static string CoreForLayout(string layout)
        {
            if (string.IsNullOrWhiteSpace(layout)) return "sigil";
            if (layout.EndsWith("_standalone", StringComparison.OrdinalIgnoreCase))
                return layout.Substring(0, layout.Length - "_standalone".Length);
            return layout;
        }

        private System.Collections.Generic.List<string> BaseArguments(string command)
        {
            var arguments = new System.Collections.Generic.List<string>
            {
                command,
                "--rom=" + SigilCli.Quote(_request.ContentPath),
                "--core=" + SigilCli.Quote(_request.SigilLayout),
                "--root=" + SigilCli.Quote(_request.SigilSaveRoot),
            };

            if (string.Equals(command, "restore", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(_restoreN64GoodName))
                arguments.Add("--n64-goodname=" + SigilCli.Quote(_restoreN64GoodName));

            if (!string.IsNullOrWhiteSpace(_request.SigilPlatform))
                arguments.Add("--platform=" + SigilCli.Quote(_request.SigilPlatform));

            foreach (var option in (_request.SigilOptions ?? "").Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var separator = option.IndexOf('=');
                if (separator <= 0)
                    continue;

                var key = option.Substring(0, separator).Trim();
                var value = option.Substring(separator + 1).Trim();
                if (key.Length > 0)
                    arguments.Add("--option=" + SigilCli.Quote(key + "=" + value));
            }

            return arguments;
        }

        internal static string Mupen64PlusGoodNameFromArtifact(string artifact)
        {
            if (string.IsNullOrWhiteSpace(artifact)) return null;

            var normalized = artifact.Replace('\\', '/');
            var stem = Path.GetFileNameWithoutExtension(normalized.Substring(normalized.LastIndexOf('/') + 1));
            var separator = stem.LastIndexOf('-');
            if (separator <= 0 || stem.Length - separator != 9) return null;
            for (var i = separator + 1; i < stem.Length; i++)
            {
                if (!Uri.IsHexDigit(stem[i])) return null;
            }

            return stem.Substring(0, separator).TrimEnd();
        }
    }
}
