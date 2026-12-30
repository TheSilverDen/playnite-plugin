using Playnite.SDK.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RomM.Settings
{
    /// <summary>
    /// Suggests Sigil's documented standalone layout and an existing, conventional save root for
    /// common Windows emulators. Roots are checked only at known locations; no drive-wide scan is
    /// performed. A missing or ambiguous root stays empty for the user to select.
    /// </summary>
    internal static class SigilSaveSyncDefaults
    {
        public static bool UsesRomDirectory(string layout) =>
            string.Equals(layout, "mgba_standalone", StringComparison.OrdinalIgnoreCase);

        // The plugin consistently falls back to the current ROM's directory when no root is
        // configured. A known emulator data root remains an optional detected convenience.
        public static bool RequiresSaveRoot(string layout) => false;

        public static bool Apply(EmulatorMapping mapping)
        {
            if (mapping?.Emulator == null || mapping.RomMPlatform == null)
                return false;

            var layout = FindLayout(mapping.Emulator.Name, mapping.RomMPlatform.Slug);
            if (layout == null)
                return false;

            mapping.SaveSyncLayout = layout;
            mapping.SaveSyncRoot = FindSaveRoot(mapping.Emulator, layout) ?? "";
            mapping.SaveSyncPlatform = mapping.RomMPlatform.Slug ?? "";
            return true;
        }

        private static string FindLayout(string emulatorName, string platformSlug)
        {
            var name = Normalize(emulatorName);
            var platform = Normalize(platformSlug);

            if (Is(platform, "psx", "ps1", "playstation", "sonyplaystation"))
            {
                if (Has(name, "duckstation")) return "duckstation";
                if (Has(name, "beetlepsxhw")) return "mednafen_psx_hw";
                if (Has(name, "beetlepsx")) return "mednafen_psx";
                if (Has(name, "swantation")) return "swanstation";
                if (Has(name, "pcsxrearmed")) return "pcsx_rearmed";
            }
            else if (Is(platform, "ps2", "playstation2"))
            {
                if (Has(name, "pcsx2", "aethersx2", "nethersx2", "armsx2")) return "pcsx2_standalone";
            }
            else if (Is(platform, "psp"))
            {
                if (Has(name, "ppsspp")) return "ppsspp_standalone";
            }
            else if (Is(platform, "psvita", "vita", "playstationvita"))
            {
                if (Has(name, "vita3k")) return "vita3k";
            }
            else if (Is(platform, "ps3", "playstation3"))
            {
                if (Has(name, "rpcs3")) return "rpcs3";
            }
            else if (Is(platform, "gamecube", "gc", "nintendogamecube", "wii", "nintendowii"))
            {
                if (Has(name, "dolphin")) return "dolphin_standalone";
            }
            else if (Is(platform, "wiiu", "nintendowiiu"))
            {
                if (Has(name, "cemu")) return "cemu";
            }
            else if (Is(platform, "switch", "nintendoswitch"))
            {
                if (Has(name, "ryujinx", "ryubing")) return "ryujinx";
                if (Has(name, "eden")) return "eden";
                if (Has(name, "citron")) return "citron";
                if (Has(name, "sudachi")) return "sudachi";
                if (Has(name, "yuzu")) return "yuzu";
                if (Has(name, "lemon")) return "lemon";
                if (Has(name, "skyline")) return "skyline";
                if (Has(name, "strato")) return "strato";
            }
            else if (Is(platform, "3ds", "nintendo3ds"))
            {
                if (Has(name, "azahar")) return "azahar";
                if (Has(name, "lime3ds")) return "lime3ds";
                if (Has(name, "citra")) return "citra";
            }
            else if (Is(platform, "nds", "ds", "nintendods"))
            {
                if (Has(name, "melonds")) return "melonds";
                if (Has(name, "desmume")) return "desmume";
            }
            else if (Is(platform, "n64", "nintendo64"))
            {
                if (Has(name, "project64")) return "project64";
                if (Has(name, "m64plusfz")) return "m64plus_fz";
                if (Has(name, "gopher64")) return "gopher64";
                if (Has(name, "mupen", "simple64", "rmg")) return "mupen64plus_standalone";
            }
            else if (Is(platform, "gb", "gbc", "gameboy", "gameboycolor"))
            {
                if (Has(name, "sameboy")) return "sameboy_standalone";
                if (Has(name, "gearboy")) return "gearboy_standalone";
                if (Has(name, "mgba")) return "mgba_standalone";
                if (Has(name, "vbam", "visualboyadvance")) return "vbam_standalone";
            }
            else if (Is(platform, "gba", "gameboyadvance"))
            {
                if (Has(name, "mgba")) return "mgba_standalone";
                if (Has(name, "vbam", "visualboyadvance")) return "vbam_standalone";
            }

            // RetroArch is resolved by its existing handler, which reads the selected core from
            // Playnite's profile. Don't replace that path with an approximate preset.
            return null;
        }

        private static string FindSaveRoot(Emulator emulator, string layout)
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var install = emulator.InstallDir;
            var candidates = new List<string>();
            Func<string, bool> hasMarker = _ => true;

            switch (layout)
            {
                case "duckstation":
                    candidates.Add(Path.Combine(localAppData, "DuckStation"));
                    candidates.Add(Path.Combine(documents, "DuckStation"));
                    candidates.Add(install);
                    hasMarker = p => HasChild(p, "memcards");
                    break;
                case "pcsx2_standalone":
                    candidates.Add(Path.Combine(documents, "PCSX2"));
                    candidates.Add(install);
                    hasMarker = p => HasChild(p, "memcards");
                    break;
                case "dolphin_standalone":
                    candidates.Add(Path.Combine(appData, "Dolphin Emulator", "User"));
                    candidates.Add(Path.Combine(documents, "Dolphin Emulator", "User"));
                    candidates.Add(InstallChild(install, "User"));
                    candidates.Add(Path.Combine(appData, "Dolphin Emulator"));
                    candidates.Add(install);
                    hasMarker = p => HasChild(p, "GC") || HasChild(p, "Wii")
                                     || HasChild(Path.Combine(p, "User"), "GC")
                                     || HasChild(Path.Combine(p, "User"), "Wii");
                    break;
                case "ppsspp_standalone":
                    candidates.Add(InstallChild(install, "memstick"));
                    candidates.Add(install);
                    candidates.Add(Path.Combine(documents, "PPSSPP"));
                    hasMarker = p => HasChild(p, "PSP") || HasChild(Path.Combine(p, "memstick"), "PSP");
                    break;
                case "vita3k":
                    candidates.Add(Path.Combine(appData, "Vita3K", "Vita3K", "ux0"));
                    candidates.Add(Path.Combine(appData, "Vita3K", "ux0"));
                    candidates.Add(InstallChild(install, "ux0"));
                    candidates.Add(InstallChild(install, "Vita3K", "ux0"));
                    hasMarker = p => HasChild(p, "user");
                    break;
                case "rpcs3":
                    candidates.Add(Path.Combine(appData, "RPCS3"));
                    candidates.Add(Path.Combine(documents, "RPCS3"));
                    candidates.Add(install);
                    hasMarker = p => HasChild(p, "dev_hdd0");
                    break;
                case "cemu":
                    candidates.Add(install);
                    candidates.Add(Path.Combine(documents, "Cemu"));
                    hasMarker = p => HasChild(p, "mlc01");
                    break;
                case "ryujinx":
                case "eden":
                case "citron":
                case "sudachi":
                case "yuzu":
                case "lemon":
                    candidates.Add(Path.Combine(appData, emulator.Name));
                    candidates.Add(install);
                    hasMarker = p => HasChild(p, "bis") || HasChild(Path.Combine(p, "user"), "save");
                    break;
                case "azahar":
                case "citra":
                case "lime3ds":
                    candidates.Add(Path.Combine(appData, emulator.Name));
                    candidates.Add(install);
                    hasMarker = p => HasChild(p, "sdmc");
                    break;
            }

            return candidates
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(Path.GetFullPath)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(p => Directory.Exists(p) && hasMarker(p));
        }

        private static bool HasChild(string path, string name)
        {
            try { return !string.IsNullOrEmpty(path) && Directory.Exists(Path.Combine(path, name)); }
            catch { return false; }
        }

        private static string InstallChild(string installDirectory, params string[] children)
        {
            return string.IsNullOrWhiteSpace(installDirectory)
                ? null
                : Path.Combine(new[] { installDirectory }.Concat(children).ToArray());
        }

        private static bool Is(string value, params string[] choices) => choices.Any(c => value == Normalize(c));

        private static bool Has(string value, params string[] choices) => choices.Any(c => value.Contains(Normalize(c)));

        private static string Normalize(string value) => new string((value ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }
}
