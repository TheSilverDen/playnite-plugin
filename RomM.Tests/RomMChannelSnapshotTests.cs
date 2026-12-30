using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RomM.Models.RomM.Rom;
using RomM.Saves;
using System;
using System.IO;
using Xunit;

namespace RomM.Tests
{
    public class RomMChannelSnapshotTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "RomMChannelTests", Guid.NewGuid().ToString("N"));

        [Fact]
        public void RomDetailReadsChannelFileId()
        {
            var rom = JsonConvert.DeserializeObject<RomMRom>("{\"id\":42,\"channel_file_id\":1234}");
            Assert.Equal(42, rom.Id);
            Assert.Equal(1234, rom.ChannelFileId);
        }

        [Fact]
        public void RetroArchSlotsUseRomPSharedSlotOrderAndNativeNames()
        {
            var target = new FileSaveTarget("retroarch", Path.Combine(_directory, "Game.srm"), null,
                "mgba", _directory, "Game");

            Assert.Equal("mgba", target.ChannelCore);
            Assert.Equal(Path.Combine(_directory, "Game.state.auto"), target.StatePath("auto"));
            Assert.Equal(Path.Combine(_directory, "Game.state"), target.StatePath("slot-1"));
            Assert.Equal(Path.Combine(_directory, "Game.state1"), target.StatePath("slot-2"));
            Assert.Equal(Path.Combine(_directory, "Game.state4"), target.StatePath("slot-5"));
            Assert.Null(target.StatePath("slot-6"));
        }

        [Fact]
        public void SnapshotManifestKeepsNullExpectedCurrentAsExplicitJsonNull()
        {
            var manifest = new RomM.Models.RomM.Save.RomMChannelManifest
            {
                RomFileId = 1234,
                ChannelId = "channel-id",
                Label = "default",
                ExpectedCurrentId = null,
            };

            var json = JObject.Parse(JsonConvert.SerializeObject(manifest));
            Assert.True(json.ContainsKey("expected_current_id"));
            Assert.Equal(Newtonsoft.Json.Linq.JTokenType.Null, json["expected_current_id"].Type);
            Assert.False(json.ContainsKey("save"));
        }

        public void Dispose()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }
    }
}
