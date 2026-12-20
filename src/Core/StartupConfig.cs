using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FramePilot;

public static class StartupConfig
{
    private const int MaxBytes = 1_048_576;
    private const string Begin = "// BEGIN FRAMEPILOT CS2";
    private const string End = "// END FRAMEPILOT CS2";
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly Regex Command = new(
        """^(?<name>[a-zA-Z0-9_+.-]+)(?:[ \t]|$)""", RegexOptions.CultureInvariant);
    private static readonly (string Key, string Value, string RussianSummary, string EnglishSummary)[] Settings =
    [
        ("fps_max", "0", "autoexec.cfg · fps_max 0 · снять игровой лимит FPS", "autoexec.cfg · fps_max 0 · remove the in-game FPS cap"),
        ("cl_allow_animated_avatars", "0", "autoexec.cfg · cl_allow_animated_avatars 0 · отключить анимацию аватаров", "autoexec.cfg · cl_allow_animated_avatars 0 · turn off animated avatars")
    ];

    private sealed record Proposal(byte[]? Original, byte[]? Suffix, string[] Changes, string? Note);
    private sealed record Backup(byte[]? Original, byte[] Suffix);

    public static string[] Plan(string? gameExe) => Inspect(gameExe).Changes;
    public static string? Explain(string? gameExe) => Inspect(gameExe).Note;

    public static bool HasBackup(string storageDir, string? gameExe)
    {
        if (gameExe is null) return false;
        return Read(JournalPath(storageDir, GameConfig(gameExe)), MaxBytes * 2) is not null;
    }

    public static void Apply(string storageDir, string[] approved, Action guard, string? gameExe)
    {
        if (approved.Length == 0) return;
        guard();
        string path = GameConfig(gameExe);
        string journal = JournalPath(storageDir, path);
        if (Read(journal, MaxBytes * 2) is not null)
            throw new InvalidOperationException(Lang.T("Уже есть копия autoexec.cfg.", "A backup of autoexec.cfg already exists."));
        var plan = Inspect(gameExe);
        if (!plan.Changes.SequenceEqual(approved) || plan.Suffix is null)
            throw new InvalidOperationException(Lang.T("План autoexec.cfg изменился. Обнови проверку.", "The autoexec.cfg plan has changed. Refresh the plan."));
        byte[] update = [..plan.Original ?? [], ..plan.Suffix];
        if (update.Length > MaxBytes)
            throw new InvalidDataException(Lang.T("autoexec.cfg слишком велик для записи.", "autoexec.cfg is too large to write."));
        Directory.CreateDirectory(Path.GetDirectoryName(journal)!);
        Write(journal, JsonSerializer.SerializeToUtf8Bytes(new Backup(plan.Original, plan.Suffix)), null, guard);
        Write(path, update, plan.Original, guard);
        if (!Equal(Read(path, MaxBytes), update))
            throw new IOException(Lang.T("Не удалось подтвердить запись autoexec.cfg. Копия сохранена.", "Could not verify the changes to autoexec.cfg. The backup is available."));
    }

    public static void Restore(string storageDir, Action guard, string? gameExe)
    {
        guard();
        string path = GameConfig(gameExe);
        string journal = JournalPath(storageDir, path);
        byte[] saved = Read(journal, MaxBytes * 2) ?? throw new InvalidOperationException(Lang.T("Копия autoexec.cfg отсутствует.", "The autoexec.cfg backup is missing."));
        Backup backup;
        try { backup = JsonSerializer.Deserialize<Backup>(saved) ?? throw new InvalidDataException(Lang.T("Копия autoexec.cfg пуста.", "The autoexec.cfg backup is empty.")); }
        catch (JsonException ex) { throw new InvalidDataException(Lang.T("Некорректная копия autoexec.cfg.", "Invalid autoexec.cfg backup."), ex); }
        var originalPlan = InspectContents(backup.Original);
        if (backup.Suffix is null || !Equal(backup.Suffix, originalPlan.Suffix))
            throw new InvalidDataException(Lang.T("Содержимое копии autoexec.cfg не прошло проверку.", "The autoexec.cfg backup failed validation."));

        byte[]? current = Read(path, MaxBytes);
        if (!Equal(current, backup.Original))
        {
            if (current is null)
                throw new InvalidOperationException(Lang.T("autoexec.cfg удалён. Копия сохранена.", "autoexec.cfg was deleted. The backup is available."));
            var content = current.AsSpan();
            ReadOnlySpan<byte> suffix = backup.Suffix;
            int offset = content.IndexOf(suffix);
            // The optional leading newline belonged to the separator before the block.
            var marker = Encoding.ASCII.GetBytes(Begin);
            int startMarker = content.IndexOf(marker);
            if (offset < 0 || content[(offset + suffix.Length)..].IndexOf(suffix) >= 0 ||
                startMarker < offset || startMarker >= offset + suffix.Length ||
                content[(startMarker + marker.Length)..].IndexOf(marker) >= 0)
                throw new InvalidOperationException(Lang.T("Блок FramePilot изменён. Копия сохранена.", "The FramePilot block has changed. The backup is available."));
            // If you added text after the block, preserve its separator from your original text.
            int trim = offset;
            if (offset + suffix.Length < current.Length && offset > 0 &&
                suffix[0] is (byte)'\r' or (byte)'\n')
                trim += suffix[0] == (byte)'\r' ? 2 : 1;
            byte[] update = [..content[..trim], ..content[(offset + suffix.Length)..]];
            if (update.Length == 0 && backup.Original is null)
                Delete(path, current, guard);
            else
                Write(path, update, current, guard);
        }
        Delete(journal, saved, guard);
    }

    private static Proposal Inspect(string? gameExe)
    {
        try
        {
            string path = GameConfig(gameExe);
            return InspectContents(Read(path, MaxBytes));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or InvalidOperationException)
        {
            return new(null, null, [], Lang.T("autoexec.cfg пропущен. ", "Skipped autoexec.cfg. ") + ex.Message);
        }
    }

    private static Proposal InspectContents(byte[]? original)
    {
        if (original is { Length: > MaxBytes })
            throw new InvalidDataException(Lang.T("autoexec.cfg слишком велик.", "autoexec.cfg is too large."));
        string body;
        try { body=Utf8.GetString(original ?? []); }
        catch (DecoderFallbackException)
        {
            // Only ASCII syntax is interpreted. Preserve e.g. Windows-1251 comments verbatim.
            body=Encoding.Latin1.GetString(original ?? []);
        }
        if (body.Contains('\0')) return new(original,null,[],Lang.T("Неподдерживаемая кодировка autoexec.cfg.", "Unsupported encoding in autoexec.cfg."));
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool indirect = false;
        bool ReadCommand(string input)
        {
            string syntax = input.Trim();
            if (syntax.Length == 0) return true;
            Match match = Command.Match(syntax);
            if (!match.Success) return false;
            string name = match.Groups["name"].Value;
            string value = syntax[match.Length..].Trim();
            if (Settings.Any(setting => name.Equals(setting.Key, StringComparison.OrdinalIgnoreCase)))
                seen[name] = value;
            else if (!name.Equals("bind", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals("unbind", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals("echo", StringComparison.OrdinalIgnoreCase))
            {
                // A command might invoke an alias, exec or change a setting indirectly.
                seen.Clear();
                indirect = true;
            }
            return true;
        }
        foreach (string rawLine in body.TrimStart('\uFEFF').Split('\n'))
        {
            string line = rawLine.TrimEnd('\r');
            // Check for quoting, comments and command separators without executing cfg text.
            bool quoted = false;
            int start = 0;
            int stop = line.Length;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '\\' && quoted && i + 1 < line.Length && line[i + 1] is '"' or '\\')
                {
                    i++;
                    continue;
                }
                if (c == '"') quoted = !quoted;
                if (c == '/' && !quoted && i + 1 < line.Length && line[i + 1] == '/')
                {
                    stop = i;
                    break;
                }
                if (c == ';' && !quoted)
                {
                    if (!ReadCommand(line[start..i]))
                        return new(original, null, [], Lang.T("Не удалось однозначно разобрать команды autoexec.cfg.", "Could not reliably parse the commands in autoexec.cfg."));
                    start = i + 1;
                }
                if (char.IsControl(c) && c != '\t')
                    return new(original, null, [], Lang.T("Не удалось однозначно разобрать команды autoexec.cfg.", "Could not reliably parse the commands in autoexec.cfg."));
            }
            if (quoted) return new(original, null, [], Lang.T("В autoexec.cfg есть незакрытая кавычка.", "autoexec.cfg contains an unclosed quote."));
            if (!ReadCommand(line[start..stop]))
                return new(original, null, [], Lang.T("Не удалось однозначно разобрать команды autoexec.cfg.", "Could not reliably parse the commands in autoexec.cfg."));
        }
        if (body.Contains(Begin, StringComparison.OrdinalIgnoreCase) || body.Contains(End, StringComparison.OrdinalIgnoreCase))
            return new(original, null, [], Lang.T("Блок FramePilot уже присутствует в autoexec.cfg.", "autoexec.cfg already contains a FramePilot block."));

        var commands = new List<string>();
        var changes = new List<string>();
        var conflicts = new List<string>();
        foreach (var setting in Settings)
        {
            if (seen.TryGetValue(setting.Key, out var args))
            {
                string value = args.Length >= 2 && args[0] == '"' && args[^1] == '"' ? args[1..^1] : args;
                if (value == setting.Value || (setting.Key == "cl_allow_animated_avatars" &&
                    value.Equals("false", StringComparison.OrdinalIgnoreCase)))
                    continue;
                conflicts.Add(setting.Key);
            }
            commands.Add($"{setting.Key} {setting.Value}");
            changes.Add(Lang.T(setting.RussianSummary, setting.EnglishSummary));
        }
        string? note = changes.Count == 0 ? Lang.T("Команды FramePilot уже заданы в autoexec.cfg.", "The FramePilot commands are already set in autoexec.cfg.") :
            conflicts.Count > 0 ? Lang.T("Блок FramePilot будет добавлен после твоих команд · ", "FramePilot will append its block after your commands · ") + string.Join(", ", conflicts) :
            indirect ? Lang.T("В autoexec.cfg есть другие команды. Блок FramePilot будет добавлен в конец.", "FramePilot will append its block after the existing commands in autoexec.cfg.") : null;
        if (changes.Count == 0) return new(original, null, [], note);
        string eol = body.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string separator = body.Length > 0 && !body.EndsWith('\n') && body != "\uFEFF" ? eol : "";
        byte[] suffix = Utf8.GetBytes(separator + string.Join(eol, new[] { Begin }.Concat(commands).Append(End)) + eol);
        if ((original?.Length ?? 0)+suffix.Length>MaxBytes)
            return new(original,null,[],Lang.T("Недостаточно места для блока в autoexec.cfg.", "Appending the FramePilot block would exceed the autoexec.cfg size limit."));
        return new(original, suffix, [..changes], note);
    }

    private static string GameConfig(string? gameExe)
    {
        if (gameExe is null || !Path.IsPathFullyQualified(gameExe))
            throw new InvalidOperationException(Lang.T("Установка CS2 не найдена.", "Could not find the CS2 installation."));
        string normalized = Path.GetFullPath(gameExe);
        var path = new FileInfo(normalized);
        var win64 = path.Directory;
        var bin = win64?.Parent;
        var game = bin?.Parent;
        if (!path.Name.Equals("cs2.exe", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(win64?.Name, "win64", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(bin?.Name, "bin", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(game?.Name, "game", StringComparison.OrdinalIgnoreCase) || game is null ||
            !File.Exists(normalized))
            throw new InvalidOperationException(Lang.T("Не удалось подтвердить путь установки CS2.", "Could not verify the CS2 installation path."));
        CheckPath(normalized);
        string cfg = Path.Combine(game.FullName, "csgo", "cfg");
        if (!Directory.Exists(cfg)) throw new InvalidOperationException(Lang.T("Папка конфигурации CS2 недоступна.", "The CS2 configuration folder is unavailable."));
        CheckPath(cfg);
        return Path.Combine(cfg, "autoexec.cfg");
    }

    private static string JournalPath(string storageDir, string path)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(OperatingSystem.IsWindows() ? path.ToUpperInvariant() : path)));
        return Path.Combine(Path.GetFullPath(storageDir), "startup", hash, "backup.json");
    }

    private static void CheckPath(string path)
    {
        for (string? part = path; part is not null; part = Path.GetDirectoryName(part))
        {
            try
            {
                if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException(Lang.T("Путь содержит ссылку или точку подключения.", "The path contains a link or mount point."));
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    private static byte[]? Read(string path, int max)
    {
        CheckPath(path);
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > max) throw new InvalidDataException(Lang.T("Файл слишком велик.", "The file is too large."));
            var buffer = new byte[(int)stream.Length];
            stream.ReadExactly(buffer);
            if (stream.ReadByte() != -1) throw new IOException(Lang.T("Файл изменился в процессе чтения.", "The file changed while it was being read."));
            return buffer;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static bool Equal(byte[]? left, byte[]? right) =>
        left is null ? right is null : right is not null && left.AsSpan().SequenceEqual(right);

    private static void Write(string path, byte[] bytes, byte[]? expected, Action guard)
    {
        CheckPath(path);
        string temp = Path.Combine(Path.GetDirectoryName(path)!, $".framepilot-{Guid.NewGuid():N}.tmp");
        bool ownTemp = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ownTemp = true;
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            guard();
            if (!Equal(Read(path, MaxBytes * 2), expected))
                throw new InvalidOperationException(Lang.T("Файл изменился в процессе записи.", "The file changed while it was being written."));
            if (expected is null) File.Move(temp, path, overwrite: false);
            else File.Replace(temp, path, null);
            ownTemp = false;
        }
        finally { if (ownTemp) File.Delete(temp); }
    }

    private static void Delete(string path, byte[] expected, Action guard)
    {
        guard();
        if (!Equal(Read(path, MaxBytes * 2), expected))
            throw new InvalidOperationException(Lang.T("Файл изменился перед восстановлением.", "The file changed before it could be restored."));
        File.Delete(path);
    }
}
