using Playnite.SDK.Models;
using System;
using System.IO;

namespace RomM.Saves.Handlers
{
    /// <summary>
    /// Uses the pinned argosy-sigil Windows CLI for emulator layouts configured on a RomM platform
    /// mapping. Sigil owns platform-specific identification and save collection; the RomM plugin
    /// continues to own negotiation, upload, download, and conflict handling.
    /// </summary>
    internal sealed class SigilCliSaveHandler : ISaveHandler
    {
        public string EmulatorTag => "sigil";

        // This handler is selected by SaveHandlerRegistry only when a platform mapping explicitly
        // supplies a sigil layout and save root. It must not claim unknown emulators by itself.
        public bool CanHandle(Emulator emulator) => false;

        public SaveTarget ResolveTarget(SaveTargetRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.SigilLayout)
                || string.IsNullOrWhiteSpace(request.ContentPath))
                return null;

            // An empty root means this game's ROM directory. This is exact for mGBA and a
            // predictable fallback for other layouts; users can set the emulator's shared data
            // folder above when that is where the emulator keeps its saves.
            if (string.IsNullOrWhiteSpace(request.SigilSaveRoot)
                && !string.IsNullOrWhiteSpace(request.ContentPath))
                request.SigilSaveRoot = Path.GetDirectoryName(request.ContentPath);

            if (string.IsNullOrWhiteSpace(request.SigilSaveRoot))
                return null;

            if (!File.Exists(SigilCli.ExecutablePath))
            {
                request.Logger?.Error($"[SaveSync] sigil.exe is missing from {SigilCli.ExecutablePath}.");
                return null;
            }

            Directory.CreateDirectory(request.SigilSaveRoot);
            return new SigilCliSaveTarget(request);
        }
    }
}
