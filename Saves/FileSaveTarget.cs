using System;
using System.IO;
using System.Globalization;
using System.Linq;

namespace RomM.Saves
{
    /// <summary>
    /// A save that is a single file on disk -- RetroArch's .srm and anything else that keeps one
    /// blob per game. Uploaded as-is rather than packed, matching what argosy-launcher sends for
    /// the same platforms, so a save round-trips between the two clients untouched.
    /// </summary>
    internal sealed class FileSaveTarget : SaveTarget
    {
        private readonly string _path;
        private readonly string _stateDirectory;
        private readonly string _stateBase;
        private readonly string _channelCore;

        /// <param name="writePath">Where a downloaded save is written when none exists locally.</param>
        /// <param name="existingPath">
        /// The file the emulator is actually using, when one was found. Everything -- hashing,
        /// upload, download -- goes to this in preference to <paramref name="writePath"/>: the
        /// emulator may keep its save somewhere the configured layout would not predict, and
        /// writing the "correct" path would leave the file it really reads untouched.
        /// </param>
        public FileSaveTarget(string emulatorTag, string writePath, string existingPath,
            string channelCore = null, string stateDirectory = null, string stateBase = null)
        {
            EmulatorTag = emulatorTag;
            _path = existingPath ?? writePath;
            _channelCore = string.IsNullOrWhiteSpace(channelCore) ? emulatorTag : channelCore;
            _stateDirectory = string.IsNullOrWhiteSpace(stateDirectory) ? Path.GetDirectoryName(_path) : stateDirectory;
            _stateBase = string.IsNullOrWhiteSpace(stateBase) ? Path.GetFileNameWithoutExtension(_path) : stateBase;
        }

        public override string EmulatorTag { get; }

        public override string ChannelCore => _channelCore;

        public override string StateDirectory => _stateDirectory;

        public override string StatePath(string slot)
        {
            if (string.IsNullOrWhiteSpace(_stateDirectory) || string.IsNullOrWhiteSpace(_stateBase)) return null;
            var index = Array.IndexOf(new[] { "auto", "slot-1", "slot-2", "slot-3", "slot-4", "slot-5" }, slot);
            if (index < 0) return null;
            var suffix = index == 0 ? ".state.auto" : (index == 1 ? ".state" : ".state" + (index - 1));
            return Path.Combine(_stateDirectory, _stateBase + suffix);
        }

        public override string Slot => "autosave";

        public override bool Exists => File.Exists(_path);

        public override string FileName => Path.GetFileName(_path);

        public override DateTime UpdatedAtUtc => new FileInfo(_path).LastWriteTimeUtc;

        public override long SizeBytes => new FileInfo(_path).Length;

        public override string ContentHash() => SaveFileHash.Md5HexFile(_path);

        public override PreparedUpload PrepareUpload()
        {
            return new PreparedUpload(_path, Path.GetFileName(_path), isTemporary: false);
        }

        public override void ApplyDownload(byte[] payload, DateTime? serverUpdatedAtUtc, string serverFileName = null,
            string restoreHint = null)
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            BackupExistingFile();

            File.WriteAllBytes(_path, payload);

            if (serverUpdatedAtUtc.HasValue)
                File.SetLastWriteTimeUtc(_path, serverUpdatedAtUtc.Value.ToUniversalTime());
        }

        private void BackupExistingFile()
        {
            if (!File.Exists(_path))
                return;

            var backupPath = _path + ".romm-backup-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture);
            File.Copy(_path, backupPath, overwrite: false);

            var backupDirectory = Path.GetDirectoryName(_path);
            if (string.IsNullOrEmpty(backupDirectory))
                backupDirectory = Directory.GetCurrentDirectory();

            foreach (var oldBackup in Directory.GetFiles(backupDirectory, Path.GetFileName(_path) + ".romm-backup-*")
                         .OrderByDescending(File.GetLastWriteTimeUtc).Skip(5))
            {
                try { File.Delete(oldBackup); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
