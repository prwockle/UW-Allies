// The launcher of Ultima Underworld: Britannia Allies (UW Allies), the co-op release: pick the game with the two buttons
// at the top, then play alone, host or join (the Play tab); the Options tab holds every switch the co-op and its mods added. Everything is drawn on a 320x200 screen in the game's own bitmap fonts over its
// own title pictures, read from the player's extracted game files (nothing of the game is part of this program), and scaled
// up in whole steps. It starts the built player the way tools\play_coop.ps1 does: a copy of its own per side under
// build\play\host (also single player) and build\play\client.
// Built by UWCoop\tools\make_launcher.ps1 with the C# compiler that comes with Windows (C# 5).
//
// For unattended checks:  --shot FILE.png [--tab play|options] [--page 0-3] [--game uw1|uw2] [--mode single|host|join]
//                         --dry FILE (write the command it would run)   --go FILE [--extra "ARGS"] (start without a window)
//                         --root DIR  --play DIR (where the copies are made)  --config FILE (the launcher's own settings)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("UW Allies")]
[assembly: AssemblyProduct("Ultima Underworld: Britannia Allies")]

internal static class Program
{
    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    [STAThread]
    private static int Main(string[] args)
    {
        try { SetProcessDPIAware(); } catch (EntryPointNotFoundException) { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        Command command = Command.Parse(args);
        Paths paths = new Paths(command);
        Settings settings = Settings.Load(paths.ConfigFile);
        command.Apply(settings);

        if (command.Shot != null)
        {
            using (LauncherForm form = new LauncherForm(paths, settings, command))
                form.SaveShot(command.Shot);
            return 0;
        }

        if (command.Dry != null)
        {
            File.WriteAllText(command.Dry, Launch.Describe(paths, settings, command.Extra));
            return 0;
        }

        if (command.Go != null)
        {
            try
            {
                Process started = Launch.Run(paths, settings, command.Extra, delegate(string line) { });
                File.WriteAllText(command.Go, "pid " + started.Id + "\r\n" + Launch.Describe(paths, settings, command.Extra));
                return 0;
            }
            catch (Exception problem)
            {
                File.WriteAllText(command.Go, "error " + problem.Message);
                return 1;
            }
        }

        Application.Run(new LauncherForm(paths, settings, command));
        return 0;
    }
}

internal sealed class Command
{
    public string Root, Play, Config, Game, Mode, Tab, Shot, Dry, Go, Extra;
    public int Page;

    public static Command Parse(string[] args)
    {
        Command c = new Command();

        for (int i = 0; i + 1 < args.Length; i++)
        {
            string value = args[i + 1];

            switch (args[i])
            {
                case "--root": c.Root = value; i++; break;
                case "--play": c.Play = value; i++; break;
                case "--config": c.Config = value; i++; break;
                case "--game": c.Game = value; i++; break;
                case "--mode": c.Mode = value; i++; break;
                case "--tab": c.Tab = value; i++; break;
                case "--page": int.TryParse(value, out c.Page); i++; break;
                case "--shot": c.Shot = value; i++; break;
                case "--dry": c.Dry = value; i++; break;
                case "--go": c.Go = value; i++; break;
                case "--extra": c.Extra = value; i++; break;
            }
        }

        return c;
    }

    public void Apply(Settings s)
    {
        if (Game != null) s.Game = Game == "uw2" ? "uw2" : "uw1";
        if (Mode != null) s.Mode = Mode;
    }
}

internal sealed class Paths
{
    public readonly string Root, PlayerDir, PlayDir, Ps1Default, Injector, ConfigFile;

    public Paths(Command command)
    {
        string own = Path.GetDirectoryName(Application.ExecutablePath);

        // the folder of a download holds the launcher and build\player side by side; in the project folder the launcher is in launcher\
        Root = Path.GetFullPath(command.Root ?? (File.Exists(Path.Combine(own, "build\\player\\UR.exe")) ? own : Path.Combine(own, "..")));
        PlayerDir = Path.Combine(Root, "build\\player");
        PlayDir = Path.GetFullPath(command.Play ?? Path.Combine(Root, "build\\play"));
        Ps1Default = Path.Combine(Root, "ps1");
        Injector = Path.Combine(Root, "UnderworldRevisited\\Tools\\PsxInject\\bin\\Release\\net10.0\\psxinject.exe");
        ConfigFile = command.Config ?? Path.Combine(own, "launcher.json");
    }

    public string UserData(string role) { return Path.Combine(PlayDir, role, "UserData"); }

    // a file of the extracted game, from whichever copy has it
    public string GameFile(string relative)
    {
        string[] bases = { UserData("host"), UserData("client"), Path.Combine(PlayerDir, "UserData"), Path.Combine(Root, "build\\play\\host\\UserData") };

        foreach (string b in bases)
        {
            string file = Path.Combine(b, "GameData", relative);
            if (File.Exists(file)) return file;
        }

        return null;
    }
}

// What the player chose; kept beside the launcher in launcher.json.
public sealed class Settings
{
    public string Game = "uw2";
    public string Mode = "single";
    public string Name = "";
    public string Port = "7777";
    public string Address = "";
    public bool Ps1Faces = true;
    public bool Ps1Music = false;
    public string Ps1Path = "";
    public string Voice = "off";
    public int VoiceVolume = 100;
    public int VoiceSensitivity = 70;
    public bool VoiceEcho = true;
    public bool Solid = true;
    public bool Hud = true;
    public string Follow = "no";
    public int Tether = 8;
    public string DamageDealt = "1";
    public string DamageTaken = "1";
    public bool XpKillerOnly = false;
    public string DownSeconds = "60";
    public bool Respawn = false;
    public string ChatKey = "Y";
    public string VoiceKey = "V";
    public string PushKey = "B";
    public string ReviveKey = "R";
    public string LookKey = "L";
    public string CallKey = "Period";
    public string VanityKey = "Backslash";

    public static Settings Load(string file)
    {
        try
        {
            if (File.Exists(file))
                return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(file, Encoding.UTF8)) ?? new Settings();
        }
        catch (Exception) { }

        return new Settings();
    }

    public void Save(string file)
    {
        try { File.WriteAllText(file, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false)); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

// The files of a copy that the Options screen reads and writes, in the port's own formats.
internal static class CopyFiles
{
    public const string PsxModId = "prwockle.psx-content-injector";

    private static readonly string[] Roles = { "host", "client" };

    private static Dictionary<string, object> ReadJson(string file)
    {
        try
        {
            if (File.Exists(file))
                return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(file, Encoding.UTF8)) ?? new Dictionary<string, object>();
        }
        catch (Exception) { }

        return new Dictionary<string, object>();
    }

    private static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, text, new UTF8Encoding(false));
    }

    public static bool CombatMusic(Paths paths)
    {
        object v;
        return ReadJson(Path.Combine(paths.UserData("host"), "combat-music.json")).TryGetValue("CombatMusic", out v) && v is bool && (bool)v;
    }

    public static void SetCombatMusic(Paths paths, bool on)
    {
        foreach (string role in Roles)
            Write(Path.Combine(paths.UserData(role), "combat-music.json"), "{\"CombatMusic\": " + (on ? "true" : "false") + "}");
    }

    public static int Warmth(Paths paths)
    {
        object v;
        if (!ReadJson(Path.Combine(paths.UserData("host"), "warm-light.json")).TryGetValue("Warmth", out v)) return 50;

        try { return (int)Math.Round(Convert.ToDouble(v) * 100.0); }
        catch (Exception) { return 50; }
    }

    public static void SetWarmth(Paths paths, int percent)
    {
        foreach (string role in Roles)
            Write(Path.Combine(paths.UserData(role), "warm-light.json"), "{\"Warmth\": " + (percent / 100.0).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");
    }

    // True Dark (the game's Assets/TrueDark): on unless its file says otherwise.
    public static bool TrueDark(Paths paths)
    {
        object v;
        return !ReadJson(Path.Combine(paths.UserData("host"), "true-dark.json")).TryGetValue("On", out v) || !(v is bool) || (bool)v;
    }

    public static void SetTrueDark(Paths paths, bool on)
    {
        foreach (string role in Roles)
            Write(Path.Combine(paths.UserData(role), "true-dark.json"), "{\"On\": " + (on ? "true" : "false") + "}");
    }

    // Perfect pixel ratios (the game's Assets/PerfectPixels): on unless its file says otherwise.
    public static bool PerfectPixels(Paths paths)
    {
        object v;
        return !ReadJson(Path.Combine(paths.UserData("host"), "perfect-pixels.json")).TryGetValue("On", out v) || !(v is bool) || (bool)v;
    }

    public static void SetPerfectPixels(Paths paths, bool on)
    {
        foreach (string role in Roles)
            Write(Path.Combine(paths.UserData(role), "perfect-pixels.json"), "{\"On\": " + (on ? "true" : "false") + "}");
    }

    // The Mods window's switch for the PSX mod (Mods\order.json), leaving the other mods' entries as they are.
    public static void SetPsxMod(string modsFolder, bool on)
    {
        string file = Path.Combine(modsFolder, "order.json");
        Dictionary<string, object> json = ReadJson(file);
        List<string> order = Strings(json, "order"), disabled = Strings(json, "disabled");

        if (on == !disabled.Contains(PsxModId)) return;

        if (on) disabled.Remove(PsxModId);
        else disabled.Add(PsxModId);

        Dictionary<string, object> written = new Dictionary<string, object>();
        written["order"] = order;
        written["disabled"] = disabled;
        Write(file, new JavaScriptSerializer().Serialize(written));
    }

    private static List<string> Strings(Dictionary<string, object> json, string key)
    {
        List<string> found = new List<string>();
        object v;

        if (json.TryGetValue(key, out v) && v is IEnumerable && !(v is string))
            foreach (object x in (IEnumerable)v) found.Add(Convert.ToString(x));

        return found;
    }
}

internal static class Launch
{
    private const string Allowed = @"[^\p{L}\p{Nd} _.\-]";

    public static string CleanName(string name)
    {
        string n = Regex.Replace(name ?? "", Allowed, "").Trim().TrimStart('-', ' ');
        return n.Length > 15 ? n.Substring(0, 15).Trim() : n;
    }

    // The copy a start runs from. Joining a host on another PC uses the host's copy, so a PC has one set of settings and one copy
    // of the game; the second copy is for a client on the same PC as its host.
    public static string Role(Settings s) { return s.Mode == "join" && SamePc(s.Address.Trim()) ? "client" : "host"; }

    public static string DiscPath(Paths paths, Settings s) { return s.Ps1Path.Length > 0 ? s.Ps1Path : paths.Ps1Default; }

    public static bool DiscFound(string path)
    {
        try
        {
            if (File.Exists(path)) return true;
            if (!Directory.Exists(path)) return false;

            foreach (string pattern in new[] { "*.cue", "*.bin", "*.iso" })
            {
                if (Directory.GetFiles(path, pattern, SearchOption.TopDirectoryOnly).Length > 0) return true;

                foreach (string inner in Directory.GetDirectories(path))
                    if (Directory.GetFiles(inner, pattern, SearchOption.TopDirectoryOnly).Length > 0) return true;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        return false;
    }

    public static List<string> Addresses()
    {
        List<string> found = new List<string>();

        try
        {
            foreach (NetworkInterface net in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (net.OperationalStatus != OperationalStatus.Up || net.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                foreach (UnicastIPAddressInformation a in net.GetIPProperties().UnicastAddresses)
                {
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork) continue;

                    string s = a.Address.ToString();
                    if (!s.StartsWith("127.") && !s.StartsWith("169.254.") && !found.Contains(s)) found.Add(s);
                }
            }
        }
        catch (Exception) { }

        // the home network's first
        found.Sort(delegate(string a, string b) { return Home(a) == Home(b) ? string.CompareOrdinal(a, b) : Home(a) ? -1 : 1; });

        return found;
    }

    private static bool Home(string address)
    {
        return address.StartsWith("192.168.") || address.StartsWith("10.") || Regex.IsMatch(address, @"^172\.(1[6-9]|2\d|3[01])\.");
    }

    private static bool SamePc(string address)
    {
        return address == "127.0.0.1" || string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase)
            || Addresses().Contains(address) || string.Equals(address, Environment.MachineName, StringComparison.OrdinalIgnoreCase);
    }

    private static string Quote(string s)
    {
        return s.IndexOf(' ') < 0 && s.IndexOf('"') < 0 ? s : "\"" + s.Replace("\"", "").TrimEnd('\\') + "\"";
    }

    public static List<string> Arguments(Paths paths, Settings s)
    {
        string dst = Path.Combine(paths.PlayDir, Role(s));
        List<string> a = new List<string> { "-portable", "-logFile", Path.Combine(dst, "player.log") };

        if (!s.Ps1Music) a.Add("-psx-music-off");

        // a campfire where a new character starts in the first game (a joining player has the host's world)

        if (s.Mode == "single") return a;

        bool host = s.Mode == "host";
        string name = CleanName(s.Name);

        Add(a, "-coop-name", name.Length > 0 ? name : host ? "Host" : "Guest");
        Add(a, "-coop-game", s.Game);

        if (host) Add(a, "-coop-host", s.Port);
        else Add(a, "-coop-join", s.Address.Trim() + ":" + s.Port);

        string disc = DiscPath(paths, s);

        if ((s.Ps1Faces || s.Ps1Music) && DiscFound(disc))
        {
            Add(a, "-coop-ps1", disc);
            if (s.Ps1Music) a.Add("-coop-ps1-music");
        }

        if (s.Voice == "open") a.Add("-coop-voice");
        if (s.Voice == "ptt") a.Add("-coop-voice-ptt");
        if (s.VoiceVolume != 100) Add(a, "-coop-voice-volume", s.VoiceVolume.ToString());
        if (s.VoiceSensitivity != 70) Add(a, "-coop-voice-sens", s.VoiceSensitivity.ToString());
        if (!s.VoiceEcho) a.Add("-coop-voice-noecho");

        if (s.ChatKey != "Y") Add(a, "-coop-chatkey", s.ChatKey);
        if (s.VoiceKey != "V") Add(a, "-coop-voicekey", s.VoiceKey);
        if (s.PushKey != "B") Add(a, "-coop-voicepushkey", s.PushKey);
        if (s.ReviveKey != "R") Add(a, "-coop-revivekey", s.ReviveKey);
        if (s.LookKey != "L") Add(a, "-coop-lookkey", s.LookKey);
        if (s.CallKey != "Period") Add(a, "-coop-callkey", s.CallKey);
        if (s.VanityKey != "Backslash") Add(a, "-coop-vanitykey", s.VanityKey);

        if (!s.Solid) a.Add("-coop-nosolid");
        if (!s.Hud) a.Add("-coop-nohud");
        if (s.DownSeconds != "60") Add(a, "-coop-downed", s.DownSeconds);

        if (host)
        {
            if (s.DamageDealt != "1") Add(a, "-coop-damage-dealt", s.DamageDealt);
            if (s.DamageTaken != "1") Add(a, "-coop-damage-taken", s.DamageTaken);
            if (s.XpKillerOnly) Add(a, "-coop-xp", "killer");
            if (s.Respawn) a.Add("-coop-respawn");
        }
        else
        {
            if (s.Follow != "no") Add(a, "-coop-follow", s.Follow);
            if (s.Follow == "glued" && s.Tether != 8) Add(a, "-coop-tether", s.Tether.ToString());

            // two copies on one PC would share the game's four save slots
            if (SamePc(s.Address.Trim())) Add(a, "-coop-saves", Path.Combine(paths.PlayDir, "client-saves"));
        }

        return a;
    }

    private static void Add(List<string> args, string key, string value)
    {
        args.Add(key);
        args.Add(value);
    }

    public static string Describe(Paths paths, Settings s, string extra)
    {
        StringBuilder line = new StringBuilder(Quote(Path.Combine(paths.PlayDir, Role(s), "UR.exe")));

        foreach (string a in Arguments(paths, s)) line.Append(' ').Append(Quote(a));

        if (!string.IsNullOrEmpty(extra)) line.Append(' ').Append(extra);

        return line.ToString();
    }

    // what keeps the game from starting, or null
    public static string Problem(Paths paths, Settings s)
    {
        if (!File.Exists(Path.Combine(paths.PlayerDir, "UR.exe")))
            return "The game (build\\player) is missing. Unpack the whole download again; when building it yourself, run tools\\build_player.ps1.";

        if (s.Mode != "single")
        {
            int port;
            if (!int.TryParse(s.Port, out port) || port < 1 || port > 65535) return "The port must be a number from 1 to 65535.";
        }

        if (s.Mode == "join" && !Regex.IsMatch(s.Address.Trim(), @"^[A-Za-z0-9][A-Za-z0-9.\-]*$"))
            return "Type the host's address first, for example 192.168.1.20.";

        return null;
    }

    public static Process Run(Paths paths, Settings s, string extra, Action<string> status)
    {
        string problem = Problem(paths, s);
        if (problem != null) throw new InvalidOperationException(problem);

        string role = Role(s);
        string dst = Path.Combine(paths.PlayDir, role);

        if (Running(dst))
            throw new InvalidOperationException(role == "client" ? "A joining game is already running." : "A game from this launcher is already running.");

        status("Copying the game...");
        Copy(paths.PlayerDir, dst);

        string userData = paths.UserData(role);
        string settingsFile = Path.Combine(userData, "settings.json");

        if (!File.Exists(settingsFile)) CreateSettings(paths, dst, settingsFile);

        SetGame(settingsFile, s.Game);
        PreparePsx(paths, s, userData, status);

        status("Starting the game...");

        StringBuilder line = new StringBuilder();
        foreach (string a in Arguments(paths, s)) line.Append(line.Length > 0 ? " " : "").Append(Quote(a));
        if (!string.IsNullOrEmpty(extra)) line.Append(' ').Append(extra);

        ProcessStartInfo start = new ProcessStartInfo(Path.Combine(dst, "UR.exe"), line.ToString());
        start.UseShellExecute = false;
        start.WorkingDirectory = dst;

        return Process.Start(start);
    }

    private static bool Running(string dst)
    {
        foreach (Process p in Process.GetProcessesByName("UR"))
        {
            try { if (p.MainModule.FileName.StartsWith(dst + "\\", StringComparison.OrdinalIgnoreCase)) return true; }
            catch (Exception) { }
        }

        return false;
    }

    private static void Copy(string from, string to)
    {
        ProcessStartInfo start = new ProcessStartInfo("robocopy.exe",
            Quote(from) + " " + Quote(to) + " /MIR /XD UserData UR_BackUpThisFolder_ButDontShipItWithYourGame /XF *.log /NFL /NDL /NJH /NJS /NP");
        start.UseShellExecute = false;
        start.CreateNoWindow = true;

        using (Process p = Process.Start(start))
        {
            p.WaitForExit();
            if (p.ExitCode >= 8) throw new InvalidOperationException("The game could not be copied (robocopy " + p.ExitCode + ").");
        }
    }

    // A new copy starts from the settings baked into the build, in an ordinary window, with the game's installation as the
    // other copy knows it (else the port looks for it itself).
    private static void CreateSettings(Paths paths, string dst, string settingsFile)
    {
        string baked = Path.Combine(dst, "UR_Data\\StreamingAssets\\CoopDefaults\\settings.json");
        JavaScriptSerializer json = new JavaScriptSerializer();
        Dictionary<string, object> data = File.Exists(baked)
            ? json.Deserialize<Dictionary<string, object>>(File.ReadAllText(baked, Encoding.UTF8))
            : new Dictionary<string, object>();

        foreach (string other in new[] { "host", "client" })
        {
            string file = Path.Combine(paths.UserData(other), "settings.json");
            if (!File.Exists(file)) continue;

            Match m = Regex.Match(File.ReadAllText(file, Encoding.UTF8), "\"GogInstallPath\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (m.Success && m.Groups[1].Value.Length > 0)
            {
                data["GogInstallPath"] = Regex.Unescape(m.Groups[1].Value);
                break;
            }
        }

        data["DisplayMode"] = 0;
        data["ResolutionWidth"] = 960;
        data["ResolutionHeight"] = 720;

        Directory.CreateDirectory(Path.GetDirectoryName(settingsFile));
        File.WriteAllText(settingsFile, json.Serialize(data), new UTF8Encoding(false));
    }

    // settings.json's Game: "" is the first game, "Uw2" the second (the port reads it at its start)
    private static void SetGame(string settingsFile, string game)
    {
        string text = File.ReadAllText(settingsFile, Encoding.UTF8);
        string value = "\"Game\": \"" + (game == "uw2" ? "Uw2" : "") + "\"";
        Regex line = new Regex("\"Game\"\\s*:\\s*\"[^\"]*\"");
        string changed = line.IsMatch(text) ? line.Replace(text, value, 1) : new Regex("\\{").Replace(text, "{" + value + ",", 1);

        if (changed != text) File.WriteAllText(settingsFile, changed, new UTF8Encoding(false));
    }

    private static void PreparePsx(Paths paths, Settings s, string userData, Action<string> status)
    {
        string mods = Path.Combine(userData, "Mods");
        string mod = Path.Combine(mods, CopyFiles.PsxModId);
        bool wanted = s.Ps1Faces || s.Ps1Music;

        if (!wanted)
        {
            if (Directory.Exists(mod)) CopyFiles.SetPsxMod(mods, false);
            return;
        }

        CopyFiles.SetPsxMod(mods, true);

        string disc = DiscPath(paths, s);
        bool pictures = Directory.Exists(Path.Combine(mod, "Faces")) && Directory.Exists(Path.Combine(mod, "Bodies"));
        bool music = File.Exists(Path.Combine(mod, "Music\\uw1\\pieces.json"));

        if (!DiscFound(disc) || !File.Exists(paths.Injector) || (pictures && (music || !s.Ps1Music))) return;

        status("Making the PlayStation content from your disc...");

        ProcessStartInfo start = new ProcessStartInfo(paths.Injector, "--disc " + Quote(disc) + " --mods " + Quote(mods) + (s.Ps1Music ? "" : " --no-music"));
        start.UseShellExecute = false;
        start.CreateNoWindow = true;

        using (Process p = Process.Start(start))
        {
            // (a failure is no reason to keep the game from starting: it says so itself in the co-op)
            if (!p.WaitForExit(300000)) p.Kill();
        }
    }
}

// One of the game's bitmap fonts (FONT*.SYS: a 12-byte header, then each character's rows and its width).
internal sealed class GameFont
{
    public int Height, Space;
    private readonly int[] widths = new int[256];
    private readonly bool[][] pixels = new bool[256][];

    public static GameFont Load(string file, int fallbackSize)
    {
        try
        {
            if (file != null)
            {
                byte[] d = File.ReadAllBytes(file);
                int size = BitConverter.ToUInt16(d, 2), height = BitConverter.ToUInt16(d, 6), rowBytes = BitConverter.ToUInt16(d, 8);

                if (size > 0 && height > 0 && height < 64 && rowBytes > 0)
                {
                    GameFont f = new GameFont();
                    f.Height = height;
                    f.Space = BitConverter.ToUInt16(d, 4);
                    int count = Math.Min(256, (d.Length - 12) / (size + 1));

                    for (int c = 0; c < count; c++)
                    {
                        int at = 12 + c * (size + 1), width = d[at + size];
                        f.widths[c] = width;
                        f.pixels[c] = new bool[width * height];

                        for (int y = 0; y < height; y++)
                            for (int x = 0; x < width; x++)
                            {
                                int b = at + y * rowBytes + (x >> 3);
                                if (b < d.Length) f.pixels[c][y * width + x] = ((d[b] >> (7 - (x & 7))) & 1) != 0;
                            }
                    }

                    return f;
                }
            }
        }
        catch (Exception) { }

        return FromSystem(fallbackSize);
    }

    // before the game has ever run there are no game files: a plain pixel rendering of a Windows font stands in
    private static GameFont FromSystem(int size)
    {
        GameFont f = new GameFont();
        f.Height = size + 1;
        f.Space = Math.Max(3, size / 2);

        // (Tahoma's hinting keeps the smallest letters readable where Courier's turn to mush)
        using (Font font = new Font(size <= 8 ? "Tahoma" : "Courier New", size, FontStyle.Bold, GraphicsUnit.Pixel))
        using (Bitmap one = new Bitmap(size * 2, size + 1))
        using (Graphics g = Graphics.FromImage(one))
        {
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;

            for (int c = 33; c < 127; c++)
            {
                g.Clear(Color.Black);
                g.DrawString(((char)c).ToString(), font, Brushes.White, -1, -1, StringFormat.GenericTypographic);

                int width = 1;
                for (int y = 0; y < one.Height; y++)
                    for (int x = 0; x < one.Width; x++)
                        if (one.GetPixel(x, y).R > 127 && x + 2 > width) width = x + 2;

                f.widths[c] = width;
                f.pixels[c] = new bool[width * f.Height];

                for (int y = 0; y < f.Height; y++)
                    for (int x = 0; x < width && x < one.Width; x++)
                        f.pixels[c][y * width + x] = one.GetPixel(x, y).R > 127;
            }
        }

        return f;
    }

    public int Width(string text)
    {
        int w = 0;
        foreach (char ch in text) w += ch == ' ' || ch > 255 || pixels[ch] == null ? Space : widths[ch];
        return w;
    }

    public void Draw(int[] screen, string text, int x, int y, int colour)
    {
        foreach (char ch in text)
        {
            if (ch == ' ' || ch > 255 || pixels[ch] == null) { x += Space; continue; }

            int width = widths[ch];

            for (int row = 0; row < Height; row++)
                for (int col = 0; col < width; col++)
                {
                    int px = x + col, py = y + row;
                    if (pixels[ch][row * width + col] && px >= 0 && px < 320 && py >= 0 && py < 200) screen[py * 320 + px] = colour;
                }

            x += width;
        }
    }
}

// A full-screen picture of the game (320 x 200 palette numbers) in its palette.
internal static class GameArt
{
    // the first game's main menu: OPSCR.BYT in palette 2
    public static int[] First(Paths paths)
    {
        try
        {
            string pic = paths.GameFile("UW1\\DATA\\OPSCR.BYT"), pals = paths.GameFile("UW1\\DATA\\PALS.DAT");
            return pic == null || pals == null ? null : Colour(File.ReadAllBytes(pic), File.ReadAllBytes(pals), 2);
        }
        catch (Exception) { return null; }
    }

    // the second game's: BYT.ARK's block 5 in palette 2
    public static int[] Second(Paths paths)
    {
        try
        {
            string ark = paths.GameFile("UW2\\DATA\\BYT.ARK"), pals = paths.GameFile("UW2\\DATA\\PALS.DAT");
            if (ark == null || pals == null) return null;

            byte[] f = File.ReadAllBytes(ark);
            int count = BitConverter.ToUInt16(f, 0), block = 5;
            if (block >= count) return null;

            int offset = BitConverter.ToInt32(f, 6 + 4 * block);
            int flags = BitConverter.ToInt32(f, 6 + 4 * count + 4 * block);
            int length = BitConverter.ToInt32(f, 6 + 8 * count + 4 * block);
            if (offset <= 0 || length <= 4 || offset + length > f.Length) return null;

            byte[] data = new byte[length];
            Array.Copy(f, offset, data, 0, length);
            if ((flags & 2) != 0) data = Unpack(data);

            return Colour(data, File.ReadAllBytes(pals), 2);
        }
        catch (Exception) { return null; }
    }

    private static int[] Colour(byte[] picture, byte[] palettes, int palette)
    {
        if (picture.Length < 64000 || palettes.Length < (palette + 1) * 768) return null;

        int[] colours = new int[256], screen = new int[64000];

        for (int i = 0; i < 256; i++)
        {
            int at = palette * 768 + i * 3;
            colours[i] = unchecked((int)0xFF000000) | (Math.Min(255, palettes[at] * 4) << 16) | (Math.Min(255, palettes[at + 1] * 4) << 8) | Math.Min(255, palettes[at + 2] * 4);
        }

        for (int i = 0; i < 64000; i++) screen[i] = colours[picture[i]];

        return screen;
    }

    // the second game's compressed block: four bytes of length, then groups of eight items, each a byte or a repeat from a ring
    private static byte[] Unpack(byte[] source)
    {
        byte[] ring = new byte[4096];
        for (int i = 0; i < 4096 - 18; i++) ring[i] = 0x20;

        MemoryStream output = new MemoryStream(64000);
        int at = 4, write = 4096 - 18, flags = 0;

        while (true)
        {
            flags >>= 1;

            if ((flags & 0x100) == 0)
            {
                if (at >= source.Length) break;
                flags = source[at++] | 0xFF00;
            }

            if ((flags & 1) != 0)
            {
                if (at >= source.Length) break;
                byte b = source[at++];
                output.WriteByte(b);
                ring[write] = b;
                write = (write + 1) & 4095;
            }
            else
            {
                if (at + 1 >= source.Length) break;
                int first = source[at++], second = source[at++];
                int from = first | ((second & 0xF0) << 4), count = (second & 15) + 3;

                for (int step = 0; step < count; step++)
                {
                    byte b = ring[(from + step) & 4095];
                    output.WriteByte(b);
                    ring[write] = b;
                    write = (write + 1) & 4095;
                }
            }

            if (output.Length > 200000) break;
        }

        return output.ToArray();
    }
}

internal sealed class LauncherForm : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private const int Cream = unchecked((int)0xFFEEDDAA), Gold = unchecked((int)0xFFFFC444), Dim = unchecked((int)0xFFA8987A),
        Edge = unchecked((int)0xFF75603C), Ink = unchecked((int)0xFF0C0906);

    private sealed class Zone
    {
        public Rectangle Area;
        public string Name;
        public Action<bool> Click;          // true: the right button
    }

    private readonly Paths paths;
    private readonly Settings settings;
    private readonly string extra;
    private readonly int zoom;
    private readonly int[] screen = new int[64000];
    private readonly Bitmap picture = new Bitmap(320, 200, PixelFormat.Format32bppRgb);
    private readonly List<Zone> zones = new List<Zone>();
    private readonly GameFont small, medium, big;
    private readonly int[] firstArt, secondArt;
    private readonly List<string> addresses;

    private const string ReleaseName = "Britannia Allies", Credit = "UW Allies v1.0 by prwockle";

    private string tab = "play";
    private int page;
    private string hover = "";
    private string field = "";          // the box being typed in
    private string listening = "";      // the key being chosen
    private string status = "";
    private bool busy;

    public LauncherForm(Paths paths, Settings settings, Command command)
    {
        this.paths = paths;
        this.settings = settings;
        extra = command.Extra;
        tab = command.Tab == "options" ? "options" : "play";
        page = Math.Max(0, Math.Min(3, command.Page));

        small = GameFont.Load(paths.GameFile("UW1\\DATA\\FONT5X6P.SYS"), 8);
        medium = GameFont.Load(paths.GameFile("UW1\\DATA\\FONTCHAR.SYS"), 11);
        big = GameFont.Load(paths.GameFile("UW1\\DATA\\FONTBIG.SYS"), 14);
        firstArt = GameArt.First(paths);
        secondArt = GameArt.Second(paths);
        addresses = Launch.Addresses();

        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        zoom = Math.Max(2, Math.Min(5, Math.Min((area.Width - 40) / 320, (int)Math.Round(area.Height / 350.0))));

        Text = "UW Allies";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(320 * zoom, 200 * zoom);
        BackColor = Color.Black;
        KeyPreview = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

        try
        {
            string icon = GameIcon();
            Icon = icon != null ? new Icon(icon) : Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch (Exception) { }

        Render();
    }

    private string GameIcon()
    {
        string file = Path.Combine(paths.UserData("host"), "settings.json");
        if (!File.Exists(file)) return null;

        Match m = Regex.Match(File.ReadAllText(file, Encoding.UTF8), "\"GogInstallPath\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        if (!m.Success || m.Groups[1].Value.Length == 0) return null;

        string folder = Regex.Unescape(m.Groups[1].Value);

        foreach (string name in new[] { "goggame-1207662463.ico", "gog.ico" })
        {
            string icon = Path.Combine(folder, name);
            if (File.Exists(icon)) return icon;
        }

        return null;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        try
        {
            int dark = 1, back = 0x00060C14, ink = 0x00AADDEE;
            DwmSetWindowAttribute(Handle, 20, ref dark, 4);
            DwmSetWindowAttribute(Handle, 35, ref back, 4);
            DwmSetWindowAttribute(Handle, 36, ref ink, 4);
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        settings.Save(paths.ConfigFile);
        base.OnFormClosing(e);
    }

    // ---- drawing -----------------------------------------------------------------------------------------------------------

    private void Fill(Rectangle r, int colour)
    {
        for (int y = Math.Max(0, r.Top); y < Math.Min(200, r.Bottom); y++)
            for (int x = Math.Max(0, r.Left); x < Math.Min(320, r.Right); x++)
                screen[y * 320 + x] = colour;
    }

    // the picture behind shows through, darker
    private void Shade(Rectangle r, int percent)
    {
        for (int y = Math.Max(0, r.Top); y < Math.Min(200, r.Bottom); y++)
            for (int x = Math.Max(0, r.Left); x < Math.Min(320, r.Right); x++)
            {
                int c = screen[y * 320 + x];
                int red = ((c >> 16) & 255) * percent / 100, green = ((c >> 8) & 255) * percent / 100, blue = (c & 255) * percent / 100;
                screen[y * 320 + x] = unchecked((int)0xFF000000) | (red << 16) | (green << 8) | blue;
            }
    }

    private void Frame(Rectangle r, int colour)
    {
        Fill(new Rectangle(r.Left, r.Top, r.Width, 1), colour);
        Fill(new Rectangle(r.Left, r.Bottom - 1, r.Width, 1), colour);
        Fill(new Rectangle(r.Left, r.Top, 1, r.Height), colour);
        Fill(new Rectangle(r.Right - 1, r.Top, 1, r.Height), colour);
    }

    private void Words(GameFont font, string text, int x, int y, int colour)
    {
        font.Draw(screen, text, x + 1, y + 1, Ink);
        font.Draw(screen, text, x, y, colour);
    }

    private void Middle(GameFont font, string text, int centre, int y, int colour)
    {
        Words(font, text, centre - font.Width(text) / 2, y, colour);
    }

    private string Fit(string text, int width)
    {
        if (small.Width(text) <= width) return text;

        while (text.Length > 1 && small.Width("..." + text) > width) text = text.Substring(1);

        return "..." + text;
    }

    private void Hot(string name, Rectangle area, Action<bool> click)
    {
        Zone zone = new Zone();
        zone.Name = name;
        zone.Area = area;
        zone.Click = click;
        zones.Add(zone);
    }

    private void Push(string name, GameFont font, string text, Rectangle r, bool chosen, Action click)
    {
        bool over = hover == name && !busy;

        Shade(r, over ? 65 : 40);
        Frame(r, chosen ? Gold : over ? Cream : Edge);
        Middle(font, text, r.Left + r.Width / 2, r.Top + (r.Height - font.Height) / 2, chosen ? Gold : Cream);
        Hot(name, r, delegate { click(); });
    }

    private void Render()
    {
        zones.Clear();

        int[] art = settings.Game == "uw2" ? secondArt : firstArt;

        if (art != null)
        {
            Array.Copy(art, screen, 64000);

            // the title lettering fills the upper half: the stone of the lower half, mirrored, in its place
            for (int y = 0; y < 100; y++) Array.Copy(screen, (199 - y) * 320, screen, y * 320, 320);
        }
        else Fill(new Rectangle(0, 0, 320, 200), unchecked((int)0xFF2A241C));

        DrawMain();

        BitmapData data = picture.LockBits(new Rectangle(0, 0, 320, 200), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        Marshal.Copy(screen, 0, data.Scan0, 64000);
        picture.UnlockBits(data);
        Invalidate();
    }

    private void DrawMain()
    {
        // the two games side by side over the panel's width
        Choice("game_uw1", "Ultima Underworld", "The Stygian Abyss", new Rectangle(20, 17, 138, 24), "uw1");
        Choice("game_uw2", "Ultima Underworld II", "Labyrinth of Worlds", new Rectangle(162, 17, 138, 24), "uw2");

        Push("tab_play", medium, "Play", new Rectangle(20, 66, 72, 15), tab == "play", delegate { Go("play"); });
        Push("tab_options", medium, "Options", new Rectangle(236, 66, 64, 15), tab == "options", delegate { Go("options"); });

        // the release's name on two lines, over and between the two tabs
        string[] words = ReleaseName.Split(' ');
        for (int i = 0; i < words.Length; i++)
            Middle(medium, words[i], 160, 50 + i * 14, Gold);

        // the options need more room than the play page; the credit gives it to them
        Rectangle panel = new Rectangle(20, 80, 280, tab == "options" ? 119 : 107);
        Shade(panel, 35);
        Frame(panel, Edge);

        if (tab == "options")
        {
            DrawOptions();
            return;
        }

        DrawPlay();

        string bottom = status.Length > 0 ? status : Credit;
        int under = small.Width(bottom) + 8;
        Shade(new Rectangle(160 - under / 2, 189, under, 11), 30);
        Middle(small, bottom, 160, 191, status.Length > 0 ? Gold : Dim);
    }

    private void Choice(string name, string title, string under, Rectangle r, string game)
    {
        bool chosen = settings.Game == game, over = hover == name && !busy;

        Shade(r, over ? 75 : 45);
        Frame(r, chosen ? Gold : over ? Cream : Edge);
        int centre = r.Left + r.Width / 2;

        Middle(medium, title, centre, r.Top + 3, chosen ? Gold : Cream);
        Middle(small, under, centre, r.Top + 14, chosen ? Cream : Dim);
        Hot(name, r, delegate { settings.Game = game; field = ""; listening = ""; status = ""; });
    }

    private void DrawPlay()
    {
        Mode("mode_single", "Single player", new Rectangle(28, 86, 86, 13), "single");
        Mode("mode_host", "Host a game", new Rectangle(117, 86, 86, 13), "host");
        Mode("mode_join", "Join a game", new Rectangle(206, 86, 86, 13), "join");

        string game = settings.Game == "uw2" ? "Ultima Underworld II" : "Ultima Underworld";
        string label = "Start";

        if (settings.Mode == "single")
        {
            Middle(medium, game, 160, 110, Cream);
            Middle(small, "Just you, with your own settings and save slots.", 160, 128, Dim);
        }
        else if (settings.Mode == "host")
        {
            Box("name", "Your name", settings.Name, "Host", 105, 128);
            Box("port", "Port", settings.Port, "7777", 118, 50);

            Words(small, "Your address", 32, 133, Cream);
            if (addresses.Count == 0) Words(small, "run ipconfig", 130, 133, Gold);

            int x = 130;
            for (int i = 0; i < addresses.Count && i < 2; i++)
            {
                string mine = addresses[i];
                if (i > 0) { Words(small, "or", x, 133, Dim); x += small.Width("or ") + 3; }
                Words(small, mine, x, 133, hover == "copy" + i ? Cream : Gold);
                Hot("copy" + i, new Rectangle(x - 2, 131, small.Width(mine) + 4, 10), delegate { Clipboard.SetText(mine); status = "Address copied."; });
                x += small.Width(mine) + 6;
            }

            Middle(small, "The other player joins " + game + " with this address.", 160, 146, Dim);
            label = "Host";
        }
        else
        {
            Box("name", "Your name", settings.Name, "Guest", 105, 128);
            Box("address", "Host's address", settings.Address, "192.168.1.20", 118, 128);
            Box("port", "Port", settings.Port, "7777", 131, 50);
            Middle(small, "Join the same game the host plays: " + game + ".", 160, 146, Dim);
            label = "Join";
        }

        Push("start", big, label, new Rectangle(100, 157, 120, 23), false, Start);
    }

    private void Mode(string name, string text, Rectangle r, string mode)
    {
        Push(name, small, text, r, settings.Mode == mode, delegate { settings.Mode = mode; field = ""; status = ""; });
    }

    private void Box(string name, string label, string value, string hint, int y, int width)
    {
        Words(small, label, 32, y + 2, Cream);

        Rectangle r = new Rectangle(128, y, width, 11);
        Fill(r, unchecked((int)0xFF14100A));
        Frame(r, field == name ? Gold : hover == "box_" + name ? Cream : Edge);

        string shown = Fit(value, width - 12);
        if (value.Length == 0 && field != name) Words(small, hint, 131, y + 3, unchecked((int)0xFF6E6250));
        else Words(small, shown, 131, y + 3, Cream);

        if (field == name) Fill(new Rectangle(132 + small.Width(shown), y + 2, 1, 7), Gold);

        Hot("box_" + name, r, delegate { field = name; });
    }

    private void DrawOptions()
    {
        string[] names = { "Mods", "Co-op", "Host rules", "Keys" };

        for (int i = 0; i < names.Length; i++)
        {
            int at = i;
            Push("page" + i, small, names[i], new Rectangle(26 + i * 68, 84, 64, 12), page == i, delegate { page = at; listening = ""; });
        }

        if (page == 0) DrawModPage();
        else if (page == 1) DrawCoopPage();
        else if (page == 2) DrawRulePage();
        else DrawKeyPage();
    }

    // one line of the options: a left click takes the next value, a right click the one before
    private void Option(int row, string label, string value, Action<int> turn)
    {
        int y = 100 + row * 10;
        string name = "option" + row;
        bool over = hover == name;
        Rectangle r = new Rectangle(22, y - 2, 276, 10);

        if (over) Shade(r, 150);

        Words(small, label, 26, y, Cream);
        Words(small, "<", 180, y, over ? Gold : Edge);
        Middle(small, value, 236, y, Gold);
        Words(small, ">", 288, y, over ? Gold : Edge);

        // the left arrow turns back
        Hot(name + "_back", new Rectangle(176, y - 2, 14, 10), delegate { turn(-1); });
        Hot(name, r, delegate(bool right) { turn(right ? -1 : 1); });
    }

    private static T Next<T>(T[] values, T now, int step)
    {
        int at = Array.IndexOf(values, now);
        return values[((at < 0 ? 0 : at + step) % values.Length + values.Length) % values.Length];
    }

    private static string OnOff(bool on) { return on ? "On" : "Off"; }

    private void DrawModPage()
    {
        Option(0, "PlayStation faces (co-op)", OnOff(settings.Ps1Faces), delegate { settings.Ps1Faces = !settings.Ps1Faces; });
        Option(1, "PlayStation music (first game)", OnOff(settings.Ps1Music), delegate { settings.Ps1Music = !settings.Ps1Music; });

        string disc = Launch.DiscPath(paths, settings);
        bool found = Launch.DiscFound(disc);
        Option(2, "PlayStation disc folder", found ? "found" : "not found", delegate { ChooseDisc(); });

        Option(3, "Combat music", OnOff(CopyFiles.CombatMusic(paths)), delegate { CopyFiles.SetCombatMusic(paths, !CopyFiles.CombatMusic(paths)); });

        int warmth = CopyFiles.Warmth(paths);
        Option(4, "Warm candle light", warmth + "%", delegate(int step)
        {
            int[] steps = { 0, 25, 50, 75, 100 };
            CopyFiles.SetWarmth(paths, Next(steps, (warmth + 12) / 25 * 25, step));
        });

        Option(5, "True Dark (wall torches)", OnOff(CopyFiles.TrueDark(paths)), delegate { CopyFiles.SetTrueDark(paths, !CopyFiles.TrueDark(paths)); });

        Option(6, "Perfect pixel ratios", OnOff(CopyFiles.PerfectPixels(paths)), delegate { CopyFiles.SetPerfectPixels(paths, !CopyFiles.PerfectPixels(paths)); });

        Middle(small, Fit(disc, 270), 160, 172, Dim);
        Middle(small, "The disc is your own Japanese PlayStation copy.", 160, 181, Dim);
        Middle(small, "Combat music, light, True Dark, pixels: also in the game.", 160, 190, Dim);
    }

    private void DrawCoopPage()
    {
        Option(0, "Voice chat", settings.Voice == "open" ? "Open mic" : settings.Voice == "ptt" ? "Push to talk" : "Off",
            delegate(int step) { settings.Voice = Next(new[] { "off", "open", "ptt" }, settings.Voice, step); });
        Option(1, "Other player's volume", settings.VoiceVolume + "%",
            delegate(int step) { settings.VoiceVolume = Next(new[] { 0, 25, 50, 75, 100 }, settings.VoiceVolume, step); });
        Option(2, "Microphone sensitivity", settings.VoiceSensitivity.ToString(),
            delegate(int step) { settings.VoiceSensitivity = Next(new[] { 30, 50, 60, 70, 80, 90, 100 }, settings.VoiceSensitivity, step); });
        Option(3, "Dungeon echo on voices", OnOff(settings.VoiceEcho), delegate { settings.VoiceEcho = !settings.VoiceEcho; });
        Option(4, "Players block each other", OnOff(settings.Solid), delegate { settings.Solid = !settings.Solid; });
        Option(5, "Other player's panel", OnOff(settings.Hud), delegate { settings.Hud = !settings.Hud; });
        Option(6, "Following the host (joining)", settings.Follow == "yes" ? "Answer yes" : settings.Follow == "glued" ? "Stay close" : "No",
            delegate(int step) { settings.Follow = Next(new[] { "no", "yes", "glued" }, settings.Follow, step); });
        Option(7, "Stay close within", settings.Tether + " squares",
            delegate(int step) { settings.Tether = Next(new[] { 4, 8, 12, 16, 24 }, settings.Tether, step); });

        Middle(small, "V turns the microphone on and off in the game.", 160, 181, Dim);
        Middle(small, "Use headphones when both play on one PC.", 160, 190, Dim);
    }

    private void DrawRulePage()
    {
        string[] dials = { "0.25", "0.5", "0.75", "1", "1.5", "2", "3", "5" };

        Option(0, "Damage the players deal", "x" + settings.DamageDealt, delegate(int step) { settings.DamageDealt = Next(dials, settings.DamageDealt, step); });
        Option(1, "Damage the players take", "x" + settings.DamageTaken, delegate(int step) { settings.DamageTaken = Next(dials, settings.DamageTaken, step); });
        Option(2, "Experience for a kill", settings.XpKillerOnly ? "Who strikes" : "Both players", delegate { settings.XpKillerOnly = !settings.XpKillerOnly; });
        Option(3, "A downed player dies after", settings.DownSeconds == "forever" ? "Never" : settings.DownSeconds + " seconds",
            delegate(int step) { settings.DownSeconds = Next(new[] { "30", "60", "120", "300", "forever" }, settings.DownSeconds, step); });
        Option(4, "Wake again instead of dying", OnOff(settings.Respawn), delegate { settings.Respawn = !settings.Respawn; });

        Middle(small, "Used when you host: the host's rules count for both.", 160, 181, Dim);
        Middle(small, "(The downed time is each player's own.)", 160, 190, Dim);
    }

    private void DrawKeyPage()
    {
        Key(0, "Chat", "ChatKey", settings.ChatKey);
        Key(1, "Microphone on and off", "VoiceKey", settings.VoiceKey);
        Key(2, "Push to talk (hold)", "PushKey", settings.PushKey);
        Key(3, "Revive the other player (hold)", "ReviveKey", settings.ReviveKey);
        Key(4, "Appearance", "LookKey", settings.LookKey);
        Key(5, "Call out to the other player", "CallKey", settings.CallKey);
        Key(6, "Look at yourself (vanity camera)", "VanityKey", settings.VanityKey);

        string also = (settings.PushKey == "B" ? "B opens bags (modern). " : "") + (settings.ChatKey == "Y" ? "Y steps left (classic)." : "");
        if (also.Length > 0) Middle(small, also.TrimEnd(), 160, 181, Dim);
        Middle(small, "Click a key, then press the new one. Esc keeps the old.", 160, 190, Dim);
    }

    private void Key(int row, string label, string name, string value)
    {
        int y = 101 + row * 11;
        Words(small, label, 26, y, Cream);

        string shown = listening == name ? "press a key" : value == "Period" ? "." : value;
        Push("key_" + name, small, shown, new Rectangle(204, y - 2, 76, 10), listening == name, delegate { listening = name; });
    }

    private void ChooseDisc()
    {
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = "The folder with your PlayStation disc image (.cue, .bin or .iso)";
            string now = Launch.DiscPath(paths, settings);
            if (Directory.Exists(now)) dialog.SelectedPath = now;
            if (dialog.ShowDialog(this) == DialogResult.OK) settings.Ps1Path = dialog.SelectedPath;
        }
    }

    private void Go(string to)
    {
        tab = to;
        field = "";
        listening = "";
        status = "";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        e.Graphics.DrawImage(picture, new Rectangle(0, 0, 320 * zoom, 200 * zoom), new Rectangle(0, 0, 320, 200), GraphicsUnit.Pixel);
    }

    public void SaveShot(string file)
    {
        using (Bitmap large = new Bitmap(960, 600))
        using (Graphics g = Graphics.FromImage(large))
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(picture, new Rectangle(0, 0, 960, 600), new Rectangle(0, 0, 320, 200), GraphicsUnit.Pixel);
            large.Save(file, ImageFormat.Png);
        }
    }

    // ---- input -------------------------------------------------------------------------------------------------------------

    private Zone At(Point p)
    {
        Point at = new Point(p.X / zoom, p.Y / zoom);

        // the first match: the small zones are added before the line they lie on
        foreach (Zone z in zones)
            if (z.Area.Contains(at)) return z;

        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        Zone z = At(e.Location);
        string name = z == null ? "" : z.Name.EndsWith("_back") ? z.Name.Substring(0, z.Name.Length - 5) : z.Name;
        Cursor = z == null || busy ? Cursors.Default : name.StartsWith("box_") ? Cursors.IBeam : Cursors.Hand;

        if (name != hover)
        {
            hover = name;
            Render();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);

        if (busy) return;

        Zone z = At(e.Location);
        field = "";

        if (z != null && (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right))
            z.Click(e.Button == MouseButtons.Right);

        if (!IsDisposed) Render();
    }

    // Windows' key names as the game's (Unity's Key) names; null for a key that cannot be bound here
    private static string GameKey(Keys key)
    {
        if (key >= Keys.A && key <= Keys.Z) return key.ToString();
        if (key >= Keys.D0 && key <= Keys.D9) return "Digit" + (key - Keys.D0);
        if (key >= Keys.NumPad0 && key <= Keys.NumPad9) return "Numpad" + (key - Keys.NumPad0);
        if (key >= Keys.F1 && key <= Keys.F12) return key.ToString();

        switch (key)
        {
            case Keys.OemPeriod: return "Period";
            case Keys.Oemcomma: return "Comma";
            case Keys.OemQuestion: return "Slash";
            case Keys.OemSemicolon: return "Semicolon";
            case Keys.OemQuotes: return "Quote";
            case Keys.OemOpenBrackets: return "LeftBracket";
            case Keys.OemCloseBrackets: return "RightBracket";
            case Keys.OemMinus: return "Minus";
            case Keys.Oemplus: return "Equals";
            case Keys.OemPipe: return "Backslash";
            case Keys.Oemtilde: return "Backquote";
            case Keys.Insert: return "Insert";
            case Keys.Delete: return "Delete";
            case Keys.Home: return "Home";
            case Keys.End: return "End";
            case Keys.PageUp: return "PageUp";
            case Keys.PageDown: return "PageDown";
            default: return null;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (busy) return;

        if (listening.Length > 0)
        {
            string key = GameKey(e.KeyCode);

            if (key != null) typeof(Settings).GetField(listening).SetValue(settings, key);

            if (key != null || e.KeyCode == Keys.Escape) listening = "";

            e.Handled = e.SuppressKeyPress = true;
            Render();
            return;
        }

        if (e.KeyCode == Keys.Escape)
        {
            if (field.Length > 0) field = "";
            else if (tab == "options") Go("play");
            else Close();
        }
        else if (e.KeyCode == Keys.Enter)
        {
            if (tab == "play") Start();
            else Go("play");
        }
        else if (e.Control && e.KeyCode == Keys.V && field.Length > 0)
        {
            foreach (char c in Clipboard.GetText().Trim()) Type(c);
        }
        else if (e.KeyCode == Keys.Tab && tab == "play" && settings.Mode != "single")
        {
            string[] order = settings.Mode == "host" ? new[] { "name", "port" } : new[] { "name", "address", "port" };
            field = order[(Array.IndexOf(order, field) + 1) % order.Length];
        }
        else return;

        e.Handled = e.SuppressKeyPress = true;

        if (!IsDisposed) Render();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return keyData == Keys.Tab || base.IsInputKey(keyData);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        return keyData != Keys.Tab && keyData != Keys.Enter && keyData != Keys.Escape && base.ProcessDialogKey(keyData);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);

        if (busy || field.Length == 0) return;

        Type(e.KeyChar);
        e.Handled = true;
        Render();
    }

    private void Type(char c)
    {
        string value = field == "name" ? settings.Name : field == "port" ? settings.Port : settings.Address;

        if (c == '\b')
        {
            if (value.Length > 0) value = value.Substring(0, value.Length - 1);
        }
        else if (field == "name" && value.Length < 15 && (char.IsLetterOrDigit(c) && c < 256 || c == ' ' || c == '_' || c == '.' || c == '-')) value += c;
        else if (field == "port" && value.Length < 5 && c >= '0' && c <= '9') value += c;
        else if (field == "address" && value.Length < 40 && c < 128 && (char.IsLetterOrDigit(c) || c == '.' || c == '-')) value += c;

        if (field == "name") settings.Name = value;
        else if (field == "port") settings.Port = value;
        else settings.Address = value;
    }

    // ---- starting ------------------------------------------------------------------------------------------------------------

    private void Start()
    {
        if (busy) return;

        string problem = Launch.Problem(paths, settings);

        if (problem != null)
        {
            status = problem;
            return;
        }

        settings.Save(paths.ConfigFile);
        busy = true;
        field = "";
        status = "Starting...";
        Render();

        Thread worker = new Thread(delegate()
        {
            try
            {
                Process game = Launch.Run(paths, settings, extra, delegate(string line) { Post(delegate { status = line; Render(); }); });
                Post(delegate { Watch(game); });
            }
            catch (Exception error)
            {
                Post(delegate { busy = false; status = error.Message; Render(); });
            }
        });
        worker.IsBackground = true;
        worker.Start();
    }

    private void Post(MethodInvoker work)
    {
        try { if (!IsDisposed) BeginInvoke(work); }
        catch (InvalidOperationException) { }
    }

    // close when the game's window is there; say so if the game ends before that
    private void Watch(Process game)
    {
        DateTime since = DateTime.UtcNow;
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        timer.Interval = 400;
        timer.Tick += delegate
        {
            game.Refresh();

            if (game.HasExited)
            {
                timer.Stop();
                busy = false;
                status = "The game closed at once: see player.log.";
                Render();
            }
            else if (game.MainWindowHandle != IntPtr.Zero || (DateTime.UtcNow - since).TotalSeconds > 90)
            {
                timer.Stop();
                Close();
            }
        };
        timer.Start();
    }
}
