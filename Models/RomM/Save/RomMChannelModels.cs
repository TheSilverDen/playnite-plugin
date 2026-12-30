using Newtonsoft.Json;
using System;
using System.Collections.Generic;

namespace RomM.Models.RomM.Save
{
    /// <summary>RomM 5.5 channel and snapshot API shapes used by RomP-compatible save sync.</summary>
    public sealed class RomMChannel
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("label")] public string Label { get; set; }
        [JsonProperty("is_own")] public bool IsOwn { get; set; }
        [JsonProperty("is_hardcore")] public bool IsHardcore { get; set; }
        [JsonProperty("rom_file_id")] public int? RomFileId { get; set; }
        [JsonProperty("created_at")] public DateTime CreatedAt { get; set; }
        [JsonProperty("current")] public RomMSnapshot Current { get; set; }
    }

    public sealed class RomMSnapshot
    {
        [JsonProperty("id")] public long Id { get; set; }
        [JsonProperty("kind")] public string Kind { get; set; }
        [JsonProperty("channel_id")] public string ChannelId { get; set; }
        [JsonProperty("is_hardcore")] public bool IsHardcore { get; set; }
        [JsonProperty("created_at")] public DateTime CreatedAt { get; set; }
        [JsonProperty("save")] public RomMSnapshotSave Save { get; set; }
        [JsonProperty("states")] public Dictionary<string, Dictionary<string, RomMSnapshotState>> States { get; set; }
    }

    public sealed class RomMSnapshotSave
    {
        [JsonProperty("id")] public long Id { get; set; }
        [JsonProperty("content_hash")] public string ContentHash { get; set; }
        [JsonProperty("shape")] public string Shape { get; set; }
        [JsonProperty("format")] public string Format { get; set; }
        [JsonProperty("emulator")] public string Emulator { get; set; }
        [JsonProperty("core")] public string Core { get; set; }
        [JsonProperty("download_path")] public string DownloadPath { get; set; }
    }

    public sealed class RomMSnapshotState
    {
        [JsonProperty("id")] public long Id { get; set; }
        [JsonProperty("file_name")] public string FileName { get; set; }
        [JsonProperty("content_hash")] public string ContentHash { get; set; }
        [JsonProperty("download_path")] public string DownloadPath { get; set; }
    }

    public sealed class RomMChannelManifest
    {
        [JsonProperty("rom_file_id")] public int RomFileId { get; set; }
        [JsonProperty("channel_id")] public string ChannelId { get; set; }
        [JsonProperty("label")] public string Label { get; set; }
        [JsonProperty("expected_current_id", NullValueHandling = NullValueHandling.Include)] public long? ExpectedCurrentId { get; set; }
        [JsonProperty("parent_snapshot_id", NullValueHandling = NullValueHandling.Include)] public long? ParentSnapshotId { get; set; }
        [JsonProperty("save", NullValueHandling = NullValueHandling.Ignore)] public RomMChannelSaveManifest Save { get; set; }
        [JsonProperty("states")] public Dictionary<string, Dictionary<string, string>> States { get; set; }
        [JsonProperty("is_hardcore")] public bool IsHardcore { get; set; }
        [JsonProperty("approve_hardcore_downgrade")] public bool ApproveHardcoreDowngrade { get; set; }
        [JsonProperty("emulator")] public string Emulator { get; set; }
        [JsonProperty("core")] public string Core { get; set; }
        [JsonProperty("core_version")] public string CoreVersion { get; set; }
    }

    public sealed class RomMChannelSaveManifest
    {
        [JsonProperty("hash")] public string Hash { get; set; }
        [JsonProperty("shape")] public string Shape { get; set; }
        [JsonProperty("format")] public string Format { get; set; }
    }
}
