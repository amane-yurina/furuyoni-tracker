using System.IO;

namespace Furuyoni;
internal sealed record Snapshot(Game[] Games, string[] Errors);
internal sealed class ReplayLibrary
{
    public const string SteamFolder = @"C:\Program Files (x86)\Steam\steamapps\common\Furuyoni Digital\replay";
    readonly string dataPath;
    string Imports => Path.Combine(dataPath, "imports");
    string Settings => Path.Combine(dataPath, "folder.txt");
    public string Folder { get; private set; }
    sealed record Entry(long Size, DateTime Stamp, Game Game);
    readonly Dictionary<string,Entry> cache = new(StringComparer.OrdinalIgnoreCase);
    public ReplayLibrary(string dataPath)
    {
        this.dataPath = dataPath;
        Folder = File.Exists(Settings) ? File.ReadAllText(Settings).Trim() : SteamFolder;
        if (Folder.Length == 0) Folder = SteamFolder;
    }
    public void SetFolder(string path)
    {
        Directory.CreateDirectory(dataPath);
        var temp = Path.Combine(dataPath, Guid.NewGuid() + ".tmp");
        try { File.WriteAllText(temp, path); File.Move(temp, Settings, true); }
        finally { File.Delete(temp); }
        Folder = path;
    }
    static byte[] Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        return bytes;
    }
    internal static bool Recoverable(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or OverflowException or ArgumentException;
    public string[] Import(IEnumerable<string> paths)
    {
        var errors = new List<string>();
        Directory.CreateDirectory(Imports);
        foreach (var path in paths)
        {
            try
            {
                if (!string.Equals(Path.GetExtension(path), ".reply", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(L.T("replyOnly"));
                var bytes = Read(path);
                var game = Game.Parse(bytes, path);
                if (!game.IsDraft) continue;
                // Preserve the original filename in history while allowing equal names with different contents.
                var dir = Path.Combine(Imports, game.Hash);
                Directory.CreateDirectory(dir);
                if (Directory.EnumerateFiles(dir, "*.reply").Any()) continue;
                var temp = Path.Combine(dir, Guid.NewGuid() + ".tmp");
                try { File.WriteAllBytes(temp, bytes); File.Move(temp, Path.Combine(dir, Path.GetFileName(path)), true); }
                finally { File.Delete(temp); }
            }
            catch (Exception e) when (Recoverable(e)) { errors.Add($"{Path.GetFileName(path)}  ·  {e.Message}"); }
        }
        return errors.ToArray();
    }
    public Snapshot Scan()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var games = new Dictionary<string,Game>();
        var errors = new List<string>();
        void ScanFolder(string directory, SearchOption option)
        {
            try
            {
                foreach (string path in Directory.EnumerateFiles(directory, "*.reply", option))
                {
                    if (!seen.Add(path)) continue;
                    try
                    {
                        var info = new FileInfo(path);
                        if (!cache.TryGetValue(path, out var entry) || entry.Size != info.Length || entry.Stamp != info.LastWriteTimeUtc)
                        {
                            entry = new(info.Length, info.LastWriteTimeUtc, Game.Parse(Read(path), path));
                            cache[path] = entry;
                        }
                        if (entry.Game.IsDraft) games.TryAdd(entry.Game.Hash, entry.Game);
                    }
                    catch (Exception e) when (Recoverable(e)) { errors.Add($"{Path.GetFileName(path)}  ·  {e.Message}"); }
                }
            }
            catch (Exception e) when (Recoverable(e)) { errors.Add($"{directory}  ·  {e.Message}"); }
        }
        ScanFolder(Folder, SearchOption.TopDirectoryOnly);
        if (Directory.Exists(Imports)) ScanFolder(Imports, SearchOption.AllDirectories);
        foreach (string stale in cache.Keys.Where(k => !seen.Contains(k)).ToArray()) cache.Remove(stale);
        return new(games.Values.OrderByDescending(g => g.Time).ThenBy(g => g.Hash).ToArray(), errors.ToArray());
    }
}
