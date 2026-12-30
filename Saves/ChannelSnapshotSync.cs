using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Playnite.SDK;
using RomM.Models.RomM.Save;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;

namespace RomM.Saves
{
    /// <summary>
    /// RomM 5.5 channel sync, using the same snapshot manifest and shared slot numbering as RomP.
    /// Local state slots use RomP's slot-1.state ... slot-5.state and auto.state files under the
    /// handler's state directory. Unrelated core banks and slots are carried forward unchanged.
    /// </summary>
    internal sealed class ChannelSnapshotSync
    {
        private static readonly string[] LocalSlots = { "auto", "slot-1", "slot-2", "slot-3", "slot-4", "slot-5" };
        private static readonly string[] SharedSlots = { "auto", "0", "1", "2", "3", "4" };
        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            DateTimeZoneHandling = DateTimeZoneHandling.Utc,
        };

        private readonly string _host;
        private readonly string _deviceId;
        private readonly int _romId;
        private readonly int _fileId;
        private readonly string _statePath;
        private readonly SaveTarget _target;
        private readonly CancellationToken _ct;
        private readonly ILogger _logger;
        private string _channelLabel = "default";

        public ChannelSnapshotSync(string host, string deviceId, int romId, int fileId,
            string recordDirectory, SaveTarget target, CancellationToken ct, ILogger logger)
        {
            _host = host;
            _deviceId = deviceId;
            _romId = romId;
            _fileId = fileId;
            _target = target;
            _logger = logger;
            var coreKey = new string((target.ChannelCore ?? "unknown")
                .Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').ToArray());
            _statePath = Path.Combine(recordDirectory,
                romId.ToString(CultureInfo.InvariantCulture) + "-" + coreKey + "-" + fileId.ToString(CultureInfo.InvariantCulture) + ".json");
            _ct = ct;
        }

        public ChannelSyncResult Sync()
        {
            var result = new ChannelSyncResult();
            try
            {
                var channels = Get<List<RomMChannel>>("api/channels?rom_file_id=" + _fileId + "&device_id=" + E(_deviceId));
                var record = LoadRecord();
                var channel = SelectChannel(channels, record);
                var current = channel?.Current;
                var local = ReadLocal();
                var remote = ReadRemote(current);
                var old = record != null && record.ChannelId == channel?.Id ? record : null;

                _logger?.Info($"[SaveSync] Channel sync rom={_romId}, file={_fileId}, " +
                    $"channels={channels?.Count ?? 0}, selected={(channel?.Label ?? "<new>")}, " +
                    $"snapshot={(current?.Id.ToString(CultureInfo.InvariantCulture) ?? "<empty>")}, " +
                    $"localSave={(local.SaveBytes != null)}, remoteSave={(current?.Save != null)}, " +
                    $"localStates={local.States.Count}, remoteStates={remote.States.Count}, core={_target.ChannelCore}.");

                if (current?.IsHardcore == true)
                {
                    result.Conflicts = 1;
                    result.Message = "The current RomM channel snapshot is hardcore. This sync left it and the local files untouched.";
                    return result;
                }

                var take = new List<string>();
                var push = new List<string>();
                var conflict = new List<string>();
                Decide("save", old?.HeldSaveHash, old?.LocalSaveHash, local.SaveHash, remote.SaveHash,
                    local.SaveHash == null, remote.SaveHash == null, take, push, conflict, adoption: old == null);
                foreach (var slot in LocalSlots)
                {
                    if (string.IsNullOrWhiteSpace(_target.StatePath(slot))) continue;
                    string heldRemote = null;
                    string heldLocal = null;
                    if (old?.HeldStates != null) old.HeldStates.TryGetValue(slot, out heldRemote);
                    if (old?.LocalStates != null) old.LocalStates.TryGetValue(slot, out heldLocal);
                    local.States.TryGetValue(slot, out var localHash);
                    remote.States.TryGetValue(slot, out var remoteHash);
                    Decide(slot, heldRemote, heldLocal, localHash, remoteHash,
                        localHash == null, remoteHash == null, take, push, conflict, adoption: old == null);
                }

                result.Conflicts = conflict.Count;
                _logger?.Info($"[SaveSync] Channel plan rom={_romId}: take=[{string.Join(",", take)}], " +
                    $"push=[{string.Join(",", push)}], conflict=[{string.Join(",", conflict)}].");

                if (take.Count > 0)
                {
                    Take(current, take, local, remote, old?.RestoreHint ?? local.RestoreHint);
                    result.Downloaded = take.Count;
                    local = ReadLocal();
                }

                if (push.Count > 0)
                {
                    channel = channel ?? NewChannel();
                    var pushed = Push(channel, current, local, push);
                    if (pushed == null)
                    {
                        result.Conflicts++;
                        result.Message = "RomM kept the concurrent snapshot as a branch. Local and remote data were preserved.";
                        return result;
                    }
                    current = pushed;
                    result.Uploaded = push.Count;
                }

                if (current != null)
                {
                    try
                    {
                        current = Get<RomMSnapshot>($"api/snapshots/{current.Id}?hold=true&device_id={E(_deviceId)}");
                    }
                    catch { /* Holding is advisory; the snapshot transfer already succeeded. */ }
                }

                if (conflict.Count == 0)
                    SaveRecord(channel?.Id, current, ReadLocal());
                else
                    result.Message = "Channel conflict: " + string.Join(", ", conflict) + ". Those local and RomM copies were kept.";
                return result;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                result.Failed = 1;
                result.Message = ex.Message;
                return result;
            }
        }

        private RomMChannel SelectChannel(List<RomMChannel> channels, ChannelRecord record)
        {
            channels = channels ?? new List<RomMChannel>();
            var label = "default";
            var matching = channels.Where(c => c.IsOwn && !c.IsHardcore && c.Current?.IsHardcore != true
                                               && string.Equals(c.Label, label, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.CreatedAt).FirstOrDefault();
            var core = _target.ChannelCore;
            var ownLine = label + " (RomP " + core + ")";
            var existingOwnLine = channels.Where(c => c.IsOwn && !c.IsHardcore && c.Current?.IsHardcore != true
                                                      && string.Equals(c.Label, ownLine, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.CreatedAt).FirstOrDefault();
            if (existingOwnLine != null)
                label = ownLine;
            if (matching?.Current?.Save != null)
            {
                var tag = matching.Current.Save.Emulator ?? matching.Current.Save.Core;
                if (!string.IsNullOrWhiteSpace(tag) && !string.Equals(tag, core, StringComparison.OrdinalIgnoreCase))
                    label = ownLine;
            }
            _channelLabel = label;

            if (record != null)
            {
                var held = channels.FirstOrDefault(c => c.IsOwn && c.Id == record.ChannelId);
                if (held != null && string.Equals(held.Label, label, StringComparison.OrdinalIgnoreCase))
                    return held;
            }
            return channels.Where(c => c.IsOwn && !c.IsHardcore && c.Current?.IsHardcore != true
                                      && string.Equals(c.Label, label, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.CreatedAt).FirstOrDefault();
        }

        private RomMChannel NewChannel() => new RomMChannel
        {
            Id = Guid.NewGuid().ToString("D"),
            Label = _channelLabel,
            IsOwn = true,
            RomFileId = _fileId,
        };

        private LocalContent ReadLocal()
        {
            var local = new LocalContent();
            if (_target.Exists)
            {
                using (var upload = _target.PrepareUpload())
                {
                    if (upload != null && File.Exists(upload.FilePath))
                    {
                        local.SaveBytes = File.ReadAllBytes(upload.FilePath);
                        local.SaveHash = _target.ContentHash();
                        local.RestoreHint = _target.RestoreHint;
                    }
                }
            }

            var root = _target.StateDirectory;
            if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root))
            {
                for (var i = 0; i < LocalSlots.Length; i++)
                {
                    var slot = LocalSlots[i];
                    var path = _target.StatePath(slot);
                    if (string.IsNullOrWhiteSpace(path)) continue;
                    if (!File.Exists(path)) continue;
                    var bytes = File.ReadAllBytes(path);
                    local.StateBytes[slot] = bytes;
                    local.States[slot] = SaveFileHash.ContentHash(bytes);
                }
            }
            return local;
        }

        private RemoteContent ReadRemote(RomMSnapshot snapshot)
        {
            var remote = new RemoteContent();
            if (snapshot?.Save != null) remote.SaveHash = snapshot.Save.ContentHash;
            if (snapshot?.States != null && snapshot.States.TryGetValue(_target.ChannelCore, out var bank))
            {
                for (var i = 0; i < LocalSlots.Length; i++)
                {
                    if (bank.TryGetValue(SharedSlots[i], out var state)) remote.States[LocalSlots[i]] = state.ContentHash;
                    else if (bank.TryGetValue(LocalSlots[i], out state)) remote.States[LocalSlots[i]] = state.ContentHash;
                }
            }
            return remote;
        }

        private void Take(RomMSnapshot snapshot, List<string> items, LocalContent local, RemoteContent remote,
            string restoreHint)
        {
            if (snapshot == null) return;
            foreach (var item in items)
            {
                if (item == "save")
                {
                    if (snapshot.Save == null) continue;
                    var bytes = GetBytes(snapshot.Save.DownloadPath);
                    _target.ApplyDownload(bytes, snapshot.CreatedAt, null, restoreHint);
                    continue;
                }
                var slotIndex = Array.IndexOf(LocalSlots, item);
                var path = _target.StatePath(item);
                if (slotIndex < 0 || string.IsNullOrWhiteSpace(path)) continue;
                var shared = SharedSlots[slotIndex];
                Dictionary<string, RomMSnapshotState> bank = null;
                RomMSnapshotState state = null;
                if (snapshot.States != null && snapshot.States.TryGetValue(_target.ChannelCore, out bank))
                {
                    if (!bank.TryGetValue(shared, out state)) bank.TryGetValue(item, out state);
                }
                if (state == null)
                {
                    if (File.Exists(path))
                    {
                        var backup = path + ".romm-backup-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
                        File.Copy(path, backup, false);
                        File.Delete(path);
                    }
                }
                else
                {
                    Directory.CreateDirectory(_target.StateDirectory);
                    var backup = path + ".romm-backup-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
                    if (File.Exists(path)) File.Copy(path, backup, false);
                    File.WriteAllBytes(path, GetBytes(state.DownloadPath));
                }
            }
        }

        private RomMSnapshot Push(RomMChannel channel, RomMSnapshot current, LocalContent local, List<string> items)
        {
            var states = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            if (current?.States != null)
            {
                foreach (var pair in current.States)
                    states[pair.Key] = pair.Value.ToDictionary(x => x.Key, x => x.Value.ContentHash ?? "", StringComparer.Ordinal);
            }
            if (!states.TryGetValue(_target.ChannelCore, out var coreBank))
                states[_target.ChannelCore] = coreBank = new Dictionary<string, string>(StringComparer.Ordinal);

            // Migrate the slot-1...slot-5 keys RomP used before RomM shared slots were added.
            for (var i = 1; i < LocalSlots.Length; i++)
            {
                if (coreBank.TryGetValue(LocalSlots[i], out var legacyHash))
                {
                    if (!coreBank.TryGetValue(SharedSlots[i], out var sharedHash))
                    {
                        coreBank[SharedSlots[i]] = legacyHash;
                    }
                    else if (!string.Equals(legacyHash, sharedHash, StringComparison.Ordinal))
                    {
                        var free = 0;
                        while (coreBank.ContainsKey(free.ToString(CultureInfo.InvariantCulture))) free++;
                        coreBank[free.ToString(CultureInfo.InvariantCulture)] = legacyHash;
                    }
                    coreBank.Remove(LocalSlots[i]);
                }
            }

            var parts = new List<KeyValuePair<string, byte[]>>();
            RomMChannelSaveManifest saveManifest = null;
            foreach (var item in items)
            {
                if (item == "save")
                {
                    if (local.SaveBytes == null) continue;
                    saveManifest = new RomMChannelSaveManifest
                    {
                        Hash = local.SaveHash,
                        Shape = IsZip(local.SaveBytes) ? "MULTI" : "SINGLE",
                        Format = "native",
                    };
                    parts.Add(new KeyValuePair<string, byte[]>("save", local.SaveBytes));
                    continue;
                }

                var index = Array.IndexOf(LocalSlots, item);
                if (index < 0) continue;
                var remoteSlot = SharedSlots[index];
                if (local.StateBytes.TryGetValue(item, out var stateBytes))
                {
                    coreBank[remoteSlot] = local.States[item];
                    var partName = "state:" + _target.ChannelCore + ":" + remoteSlot;
                    parts.Add(new KeyValuePair<string, byte[]>(partName, stateBytes));
                }
                else
                {
                    coreBank.Remove(remoteSlot);
                }
                coreBank.Remove(item); // Drop RomP's older unshared slot key during migration.
            }

            var manifest = new RomMChannelManifest
            {
                RomFileId = _fileId,
                ChannelId = channel.Id,
                Label = channel.Label,
                ExpectedCurrentId = current?.Id,
                ParentSnapshotId = current?.Id,
                Save = saveManifest,
                States = states,
                IsHardcore = false,
                ApproveHardcoreDowngrade = false,
                Emulator = _target.ChannelCore,
                Core = _target.ChannelCore,
                CoreVersion = null,
            };

            using (var form = new MultipartFormDataContent())
            {
                form.Add(new StringContent(JsonConvert.SerializeObject(manifest)), "manifest");
                foreach (var part in parts)
                {
                    var fileName = part.Key == "save" ? _target.FileName : StateFileName(part.Key.Substring(part.Key.LastIndexOf(':') + 1));
                    form.Add(new ByteArrayContent(part.Value), part.Key, fileName);
                }
                using (var response = HttpClientSingleton.Instance.PostAsync(
                    Url("api/snapshots?device_id=" + E(_deviceId)), form, _ct).GetAwaiter().GetResult())
                {
                    _logger?.Info($"[SaveSync] POST /api/snapshots rom={_romId} returned {(int)response.StatusCode}.");
                    if ((int)response.StatusCode == 409) return null;
                    var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    if (!response.IsSuccessStatusCode)
                        throw new HttpRequestException($"POST /api/snapshots returned {(int)response.StatusCode}: {body}");
                    return JsonConvert.DeserializeObject<RomMSnapshot>(body, JsonSettings);
                }
            }
        }

        private static void Decide(string item, string heldRemote, string heldLocal, string mine, string theirs,
            bool missingLocal, bool missingRemote, List<string> take, List<string> push, List<string> conflict, bool adoption)
        {
            if (mine == theirs) return;
            if (item == "save")
            {
                if (missingLocal && !missingRemote) { take.Add(item); return; }
                if (!missingLocal && missingRemote) { push.Add(item); return; }
            }
            if (adoption)
            {
                if (missingLocal && !missingRemote) take.Add(item);
                else if (!missingLocal && missingRemote) push.Add(item);
                else if (item == "auto") push.Add(item);
                else conflict.Add(item);
                return;
            }
            var changedHere = mine != heldLocal;
            var changedThere = theirs != heldRemote;
            if (!changedHere && changedThere) take.Add(item);
            else if (changedHere && !changedThere) push.Add(item);
            else if (changedHere && changedThere) conflict.Add(item);
        }

        private void SaveRecord(string channelId, RomMSnapshot snapshot, LocalContent local)
        {
            var record = new ChannelRecord
            {
                ChannelId = channelId,
                HeldSnapshotId = snapshot?.Id,
                HeldSaveHash = snapshot?.Save?.ContentHash,
                LocalSaveHash = local.SaveHash,
                RestoreHint = local.RestoreHint,
                HeldStates = new Dictionary<string, string>(StringComparer.Ordinal),
                LocalStates = new Dictionary<string, string>(local.States, StringComparer.Ordinal),
            };
            var bank = snapshot?.States != null && snapshot.States.TryGetValue(_target.ChannelCore, out var found) ? found : null;
            foreach (var slot in LocalSlots)
            {
                if (string.IsNullOrWhiteSpace(_target.StatePath(slot))) continue;
                var index = Array.IndexOf(LocalSlots, slot);
                if (bank != null && bank.TryGetValue(SharedSlots[index], out var state)) record.HeldStates[slot] = state.ContentHash;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(_statePath));
            File.WriteAllText(_statePath, JsonConvert.SerializeObject(record, Formatting.Indented));
        }

        private ChannelRecord LoadRecord()
        {
            try { return File.Exists(_statePath) ? JsonConvert.DeserializeObject<ChannelRecord>(File.ReadAllText(_statePath)) : null; }
            catch { return null; }
        }

        private T Get<T>(string relative)
        {
            using (var response = HttpClientSingleton.Instance.GetAsync(Url(relative), _ct).GetAwaiter().GetResult())
            {
                var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"GET {relative} returned {(int)response.StatusCode}: {body}");
                return JsonConvert.DeserializeObject<T>(body, JsonSettings);
            }
        }

        private byte[] GetBytes(string path)
        {
            var url = Url(path.TrimStart('/'));
            if (Uri.TryCreate(path, UriKind.Absolute, out var absolute))
            {
                var server = new Uri(_host.TrimEnd('/') + "/");
                if (!string.Equals(absolute.Scheme, server.Scheme, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(absolute.Authority, server.Authority, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("RomM returned a snapshot download URL on a different server.");
                url = absolute.ToString();
            }
            using (var response = HttpClientSingleton.Instance.GetAsync(url, _ct).GetAwaiter().GetResult())
            {
                response.EnsureSuccessStatusCode();
                return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            }
        }

        private string Url(string relative) => _host.TrimEnd('/') + "/" + relative.TrimStart('/');
        private static string E(string value) => WebUtility.UrlEncode(value ?? "");

        private string StateFileName(string sharedSlot)
        {
            var name = Path.GetFileNameWithoutExtension(_target.FileName);
            var index = Array.IndexOf(SharedSlots, sharedSlot);
            var ext = index == 0 ? "state.auto" : "state" + (index - 1).ToString(CultureInfo.InvariantCulture);
            var path = index >= 0 ? _target.StatePath(LocalSlots[index]) : null;
            var written = !string.IsNullOrWhiteSpace(path) && File.Exists(path)
                ? File.GetLastWriteTimeUtc(path) : DateTime.UtcNow;
            var time = written.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture);
            return name + " [" + time + "]." + ext;
        }

        private static bool IsZip(byte[] bytes) => bytes != null && bytes.Length >= 4
            && bytes[0] == 0x50 && bytes[1] == 0x4b && (bytes[2] == 0x03 || bytes[2] == 0x05 || bytes[2] == 0x07);

        private sealed class LocalContent
        {
            public byte[] SaveBytes;
            public string SaveHash;
            public string RestoreHint;
            public Dictionary<string, byte[]> StateBytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public Dictionary<string, string> States = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        private sealed class RemoteContent
        {
            public string SaveHash;
            public Dictionary<string, string> States = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        private sealed class ChannelRecord
        {
            public string ChannelId { get; set; }
            public long? HeldSnapshotId { get; set; }
            public string HeldSaveHash { get; set; }
            public string LocalSaveHash { get; set; }
            public string RestoreHint { get; set; }
            public Dictionary<string, string> HeldStates { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
            public Dictionary<string, string> LocalStates { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    internal sealed class ChannelSyncResult
    {
        public int Uploaded { get; set; }
        public int Downloaded { get; set; }
        public int Conflicts { get; set; }
        public int Failed { get; set; }
        public string Message { get; set; }
    }
}
