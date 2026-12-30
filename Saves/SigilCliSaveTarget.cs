using Newtonsoft.Json.Linq;
using RomM.Saves.Handlers;
using System;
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
        private long _size;
        private DateTime _updatedAtUtc;
        private bool _exists;

        public SigilCliSaveTarget(SaveTargetRequest request)
        {
            _request = request;
            _workDirectory = Path.Combine(Path.GetTempPath(), "RomM-Sigil", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_workDirectory);
        }

        public override string EmulatorTag => "sigil";
        public override string ChannelCore => CoreForLayout(_request.SigilLayout);
        public override string StateDirectory => _request.SigilSaveRoot;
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

        public override void ApplyDownload(byte[] payload, DateTime? serverUpdatedAtUtc, string serverFileName = null)
        {
            Collect();
            BackupCurrentUnit();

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

            return members
                .Select(m => m["path"]?.Value<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => Path.Combine(_request.SigilSaveRoot, p.Replace('/', Path.DirectorySeparatorChar)))
                .Where(File.Exists)
                .Select(File.GetLastWriteTimeUtc)
                .DefaultIfEmpty(DateTime.MinValue)
                .Max();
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
    }
}
