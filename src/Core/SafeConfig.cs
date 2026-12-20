using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FramePilot;

public sealed record Edit(string FileName, string Key, string Before, string After);

public sealed class SafeConfig(string configDir, string storageDir)
{
    private const int MaxConfigBytes = 2 * 1024 * 1024;
    private const int MaxJournalBytes = 12 * 1024 * 1024;
    private static readonly Regex Integer = new(@"\A[0-9]{1,10}\z", RegexOptions.CultureInvariant);
    private static readonly Regex Token = new(
        """\G(?:\s+|//[^\r\n]*|(?<string>"(?:\\[^\r\n]|[^"\\\r\n])*")|(?<open>\{)|(?<close>\}))""",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));
    private readonly string configPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(configDir));
    private readonly string storagePath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(storageDir));

    private string JournalPath
    {
        get
        {
            var identity = OperatingSystem.IsWindows() ? configPath.ToUpperInvariant() : configPath;
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
            return Path.Combine(storagePath, hash, "backup.json");
        }
    }

    // The caller may reject each replacement by throwing InvalidOperationException.
    public Action? BeforeConfigWrite { get; init; }

    public IReadOnlyList<Edit> ReadBackupEdits() =>
        RunProtected(() => Array.AsReadOnly(ReadValidatedBackup(JournalPath).Edits));

    public bool HasBackup => RunProtected(() =>
    {
        CheckPath(JournalPath, allowMissing: true);
        return File.Exists(JournalPath);
    });

    public void Apply(IReadOnlyList<Edit> edits)
    {
        RunProtected(() =>
        {
            ArgumentNullException.ThrowIfNull(edits);
            Edit[] plan = edits.ToArray();
            Validate(plan);
            if (HasBackup)
                throw new InvalidOperationException(Lang.T("Сначала восстановите настройки из активной резервной копии.", "Restore your settings from the active backup first."));

            var patches = PreparePatches(plan, restoring: false);
            var journal = JournalPath;
            Directory.CreateDirectory(Path.GetDirectoryName(journal)!);
            CheckPath(journal, allowMissing: true);
            var originals = patches.Select(patch => new Original(Path.GetFileName(patch.Path),
                patch.Before, Convert.ToHexString(SHA256.HashData(patch.Before)))).ToArray();
            WriteAtomic(journal, JsonSerializer.SerializeToUtf8Bytes(new Journal(plan, originals)), replace: false);
            try
            {
                ApplyPatches(patches);
                VerifyValues(plan, restoring: false);
            }
            catch (Exception applyError) when (IsStorageError(applyError))
            {
                try
                {
                    Restore();
                }
                catch (Exception recoveryError) when (IsStorageError(recoveryError))
                {
                    throw new IOException(
                        Lang.T("Копия сохранена. ", "The backup is available. ") + recoveryError.Message + Lang.T(" Повтори восстановление.", " Try restoring again."),
                        new AggregateException(applyError, recoveryError));
                }

                throw new IOException(Lang.T("Применение прервано. Внесённые изменения отменены.", "The operation stopped and the changes were rolled back."), applyError);
            }

            return true;
        });
    }

    // Retire only visual keys. A value picked in-game since the last apply belongs to the user.
    // If interrupted after restoring the video file, retry accepts keys already at their original value.
    public Edit[] RestoreGraphics(IReadOnlyList<Edit> approved, Action<string> log) => RunProtected(() =>
    {
        var (edits, payload)=ReadValidatedBackup(JournalPath);
        if (!edits.SequenceEqual(approved)) throw new InvalidOperationException(Lang.T("Копия изменилась. Обнови план.", "The backup has changed. Refresh the plan."));
        var visual=edits.Where(PerformancePlan.IsVisual).ToArray();
        if (visual.Length==0) return Array.Empty<Edit>();
        var path=Path.Combine(configPath,Planner.Video);
        var content=Encoding.Latin1.GetString(ReadFile(path,MaxConfigBytes));
        var locations=ReadValueLocations(content,visual.Select(e=>e.Key));
        string? Current(Edit e) => locations.TryGetValue(e.Key,out var pos)
            ? content.Substring(pos.Start,pos.Length) : null;
        bool Resolution(Edit e) => e.Key is "setting.defaultres" or "setting.defaultresheight";
        bool restoreSize=visual.Where(Resolution).All(e=>Current(e)==e.After);
        var restore=visual.Where(e=>Current(e)==e.After && (!Resolution(e)||restoreSize)).ToArray();
        foreach (var e in visual.Except(restore))
            log(PerformancePlan.Label(e.Key)+Lang.T(" · текущее значение сохранено.", " · kept the current value."));
        var remaining=edits.Where(e=>!PerformancePlan.IsVisual(e)).ToArray();
        var original=JsonSerializer.Deserialize<Journal>(payload)!;
        var keep=original.Originals.Where(o=>remaining.Any(e=>e.FileName==o.FileName)).ToArray();
        if (remaining.Length!=0) { Validate(remaining); ValidateOriginals(remaining,keep); }
        var patches=PreparePatches(restore,restoring:true);
        if (patches.Any(p=>Encoding.Latin1.GetString(p.Before)!=content))
            throw new InvalidOperationException(Lang.T("Настройки изменились. Проверь профиль ещё раз.", "Your settings have changed. Review the profile again."));
        ApplyPatches(patches);
        VerifyValues(restore,restoring:true);
        BeforeConfigWrite?.Invoke();
        if (!ReadFile(JournalPath,MaxJournalBytes).AsSpan().SequenceEqual(payload))
            throw new InvalidOperationException(Lang.T("Резервная копия изменилась.", "The backup has changed."));
        if (remaining.Length==0) File.Delete(JournalPath);
        else WriteAtomic(JournalPath,JsonSerializer.SerializeToUtf8Bytes(new Journal(remaining,keep)),
            replace:true,expected:payload,beforeReplace:BeforeConfigWrite);
        return restore;
    });

    public void Restore()
    {
        RunProtected(() =>
        {
            var journal = JournalPath;
            var (plan, payload) = ReadValidatedBackup(journal);

            // A crash can leave individual keys at either side of the edit.
            // Only the keys in the journal are restored and every file is checked before writing.
            var patches = PreparePatches(plan, restoring: true);
            ApplyPatches(patches);
            VerifyValues(plan, restoring: true);
            CheckPath(journal, allowMissing: false);
            if (!ReadFile(journal, MaxJournalBytes).AsSpan().SequenceEqual(payload))
                throw new InvalidOperationException(Lang.T("Резервная копия изменилась в процессе восстановления.", "The backup changed while it was being restored."));

            File.Delete(journal);
            return true;
        });
    }

    private (Edit[] Edits, byte[] Payload) ReadValidatedBackup(string journal)
    {
        if (!HasBackup)
            throw new InvalidOperationException(Lang.T("Активная резервная копия отсутствует.", "No active backup was found."));

        var payload = ReadFile(journal, MaxJournalBytes);
        var backup = JsonSerializer.Deserialize<Journal>(payload)
            ?? throw new InvalidDataException(Lang.T("Резервная копия пуста.", "The backup is empty."));
        Edit[] plan = backup.Edits ?? [];
        Validate(plan);
        ValidateOriginals(plan, backup.Originals ?? []);
        return (plan, payload);
    }

    private static bool IsStorageError(Exception ex) =>
        ex is IOException or InvalidOperationException or UnauthorizedAccessException or JsonException or RegexMatchTimeoutException;

    private static T RunProtected<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(Lang.T("Некорректный формат резервной копии.", "Invalid backup format."), ex);
        }
        catch (RegexMatchTimeoutException ex)
        {
            throw new InvalidDataException(Lang.T("Не удалось разобрать конфигурацию.", "Could not parse the configuration."), ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException(Lang.T("Нет доступа к файлу настроек или резервной копии.", "Access denied to the settings or backup file."), ex);
        }
        catch (IOException ex) when (ex.GetType() != typeof(IOException))
        {
            throw new IOException(Lang.T("Не удалось открыть файл настроек или резервной копии.", "Could not open the settings or backup file."), ex);
        }
    }

    private static void Validate(Edit[] plan)
    {
        if (plan.Length is < 1 or > 14)
            throw new InvalidDataException(Lang.T("Недопустимый размер плана.", "The plan size is invalid."));

        var keys = new HashSet<(string, string)>();
        foreach (var edit in plan)
        {
            if (edit is null || !ValidEdit(edit) || !keys.Add((edit.FileName, edit.Key)))
            {
                throw new InvalidDataException(Lang.T("План содержит недопустимую или повторяющуюся настройку.", "The plan contains an unsupported or duplicate setting."));
            }
        }
        var width=plan.SingleOrDefault(e=>e.Key=="setting.defaultres");
        var height=plan.SingleOrDefault(e=>e.Key=="setting.defaultresheight");
        if ((width?.Before,height?.Before) is not ((null,null) or ("2560","1440") or ("3840","2160")))
            throw new InvalidDataException(Lang.T("Неполная или неизвестная пара разрешения CS2.", "Incomplete or unsupported CS2 resolution."));
    }

    private static bool ValidEdit(Edit edit)
    {
        if (edit.Before == edit.After)
            return false;

        if (PerformancePlan.Allows(edit)) return true;
        return (edit.FileName, edit.Key) switch
        {
            ("cs2_video.txt", "setting.mat_vsync") => ValidValue(edit.Before) && edit.After == "0",
            ("cs2_video.txt", "setting.msaa_samples") => ValidValue(edit.Before) && edit.After is "2" or "4",
            ("cs2_machine_convars.vcfg", "fps_max") => ValidValue(edit.Before) && edit.After is "1000" or "0",
            ("cs2_machine_convars.vcfg", "cl_allow_animated_avatars") => (edit.Before, edit.After) is
                ("true", "false") or ("1", "0"),
            _ => false
        };
    }

    private static bool ValidValue(string? value) => value is not null && value.Length <= 10 &&
        Integer.IsMatch(value) &&
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private static void ValidateOriginals(Edit[] plan, Original[] originals)
    {
        var groups = plan.GroupBy(edit => edit.FileName).ToArray();
        if (originals.Length != groups.Length)
            throw new InvalidDataException(Lang.T("Не все исходные файлы присутствуют в резервной копии.", "The backup is missing original files."));

        foreach (var edits in groups)
        {
            var matching = originals.Where(original => original?.FileName == edits.Key).ToArray();
            if (matching.Length != 1 || matching[0].Bytes is not { Length: > 0 and <= MaxConfigBytes } bytes ||
                matching[0].Sha256 != Convert.ToHexString(SHA256.HashData(bytes)))
            {
                throw new InvalidDataException(Lang.T($"Исходный файл {edits.Key} повреждён или отсутствует.", $"The original file {edits.Key} is corrupted or missing."));
            }

            string contents = Encoding.Latin1.GetString(bytes);
            var locations = ReadValueLocations(contents, edits.Select(edit => edit.Key));
            foreach (var edit in edits)
            {
                if (!locations.TryGetValue(edit.Key, out var location) ||
                    !contents.AsSpan(location.Start, location.Length).SequenceEqual(edit.Before))
                {
                    throw new InvalidDataException(Lang.T($"Исходное значение {edit.Key} не совпадает с резервной копией.", $"The original value of {edit.Key} differs from the backup."));
                }
            }
        }
    }

    private void VerifyValues(Edit[] plan, bool restoring)
    {
        foreach (var group in plan.GroupBy(edit => edit.FileName))
        {
            var content = Encoding.Latin1.GetString(ReadFile(Path.Combine(configPath, group.Key), MaxConfigBytes));
            var locations = ReadValueLocations(content, group.Select(edit => edit.Key));
            foreach (var edit in group)
            {
                var expected = restoring ? edit.Before : edit.After;
                if (!locations.TryGetValue(edit.Key, out var location) ||
                    !content.AsSpan(location.Start, location.Length).SequenceEqual(expected))
                    throw new IOException(Lang.T($"После записи не удалось подтвердить {edit.Key} в файле {group.Key}.", $"Could not verify {edit.Key} after writing {group.Key}."));
            }
        }
    }

    private List<Patch> PreparePatches(Edit[] plan, bool restoring)
    {
        var patches = new List<Patch>();
        foreach (var edits in plan.GroupBy(edit => edit.FileName))
        {
            var path = Path.Combine(configPath, edits.Key);
            byte[] before = ReadFile(path, MaxConfigBytes);

            // Latin-1 maps one byte to one code unit. All syntax and replacement values are ASCII.
            // This preserves original line breaks, BOM and characters in all other settings.
            string contents = Encoding.Latin1.GetString(before);
            var locations = ReadValueLocations(contents, edits.Select(edit => edit.Key));
            var replacements = new List<(int Start, int Length, string Value)>();
            foreach (var edit in edits)
            {
                if (!locations.TryGetValue(edit.Key, out var location))
                    throw new InvalidDataException(Lang.T($"В файле {edits.Key} отсутствует настройка {edit.Key}.", $"The file {edits.Key} is missing the setting {edit.Key}."));

                string value = contents.Substring(location.Start, location.Length);
                if (restoring && value == edit.Before)
                    continue;
                if (value != (restoring ? edit.After : edit.Before))
                    throw new InvalidOperationException(Lang.T($"Значение {edit.Key} в файле {edits.Key} изменилось. Файл сохранён без изменений.", $"The value of {edit.Key} in {edits.Key} has changed. The file was left as is."));

                replacements.Add((location.Start, location.Length, restoring ? edit.Before : edit.After));
            }

            if (replacements.Count == 0)
                continue;

            var updated = new StringBuilder(contents);
            foreach (var replacement in replacements.OrderByDescending(value => value.Start))
                updated.Remove(replacement.Start, replacement.Length).Insert(replacement.Start, replacement.Value);
            patches.Add(new Patch(path, before, Encoding.Latin1.GetBytes(updated.ToString())));
        }

        return patches;
    }

    private static Dictionary<string, (int Start, int Length)> ReadValueLocations(
        string contents, IEnumerable<string> keys)
    {
        var targets = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
        var locations = new Dictionary<string, (int, int)>(StringComparer.OrdinalIgnoreCase);
        int cursor = contents.StartsWith("\u00ef\u00bb\u00bf", StringComparison.Ordinal) ? 3 : 0;
        string? pendingKey = null;
        int depth = 0;
        while (cursor < contents.Length)
        {
            Match match = Token.Match(contents, cursor);
            if (!match.Success || match.Index != cursor)
                throw new InvalidDataException(Lang.T("Конфигурация содержит неожиданный синтаксис.", "Unexpected syntax in the configuration."));

            cursor += match.Length;
            var token = match.Groups["string"];
            if (token.Success)
            {
                int start = token.Index + 1;
                int length = token.Length - 2;
                if (pendingKey is null)
                    pendingKey = contents.Substring(start, length);
                else
                {
                    if (targets.Contains(pendingKey) && !locations.TryAdd(pendingKey, (start, length)))
                        throw new InvalidDataException(Lang.T($"Настройка {pendingKey} встречается несколько раз.", $"The configuration contains more than one entry for {pendingKey}."));

                    pendingKey = null;
                }
            }
            else if (match.Groups["open"].Success)
            {
                if (pendingKey is null || targets.Contains(pendingKey))
                    throw new InvalidDataException(Lang.T("Не удалось разобрать блок конфигурации.", "Could not parse the configuration block."));

                pendingKey = null;
                depth++;
            }
            else if (match.Groups["close"].Success)
            {
                if (pendingKey is not null || --depth < 0)
                    throw new InvalidDataException(Lang.T("Не удалось разобрать границы блока конфигурации.", "Could not determine where the configuration block starts or ends."));
            }
        }

        if (depth != 0 || pendingKey is not null)
            throw new InvalidDataException(Lang.T("Конфигурация обрывается внутри блока.", "The file ends inside a configuration block."));

        return locations;
    }

    private void ApplyPatches(List<Patch> patches)
    {
        foreach (var patch in patches)
        {
            WriteAtomic(patch.Path, patch.After, replace: true, expected: patch.Before, beforeReplace: BeforeConfigWrite);
        }
    }

    private static byte[] ReadFile(string path, int maxLength)
    {
        CheckPath(path, allowMissing: false);
        using var stream = File.OpenRead(path);
        if (stream.Length > maxLength)
            throw new InvalidDataException(Lang.T("Файл настроек или резервной копии слишком велик.", "The settings or backup file is too large."));

        byte[] data = new byte[(int)stream.Length];
        stream.ReadExactly(data);
        if (stream.ReadByte() != -1)
            throw new IOException(Lang.T("Размер файла изменился в процессе чтения.", "The file size changed while it was being read."));

        return data;
    }

    private static void CheckPath(string path, bool allowMissing)
    {
        for (string? part = path; part is not null; part = Path.GetDirectoryName(part))
        {
            try
            {
                var attributes = File.GetAttributes(part);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException(Lang.T("Ссылки и точки подключения в пути настроек не поддерживаются.", "Links and mount points in the settings path are unsupported."));

                if (part == path && (attributes & FileAttributes.Directory) != 0)
                    throw new InvalidDataException(Lang.T("По пути к файлу настроек находится каталог.", "A directory was found at the settings file path."));
            }
            catch (FileNotFoundException) when (allowMissing) { }
            catch (DirectoryNotFoundException) when (allowMissing) { }
        }
    }

    private static void WriteAtomic(string path, byte[] data, bool replace, byte[]? expected = null,
        Action? beforeReplace = null)
    {
        CheckPath(path, allowMissing: !replace);
        string temp = Path.Combine(Path.GetDirectoryName(path)!, $".framepilot-{Guid.NewGuid():N}.tmp");
        bool ownTemp = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ownTemp = true;
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }

            CheckPath(path, allowMissing: !replace);
            if (replace)
            {
                beforeReplace?.Invoke();
                // Check after flushing and after the callback, which can introduce more delay.
                if (expected == null || !ReadFile(path, MaxConfigBytes).AsSpan().SequenceEqual(expected))
                    throw new InvalidOperationException(Lang.T("Файл настроек изменился в процессе записи. Повторите попытку.", "The settings file changed while it was being written. Try again."));
                beforeReplace?.Invoke();
                File.Replace(temp, path, destinationBackupFileName: null);
            }
            else
                File.Move(temp, path, overwrite: false);
            ownTemp = false;
        }
        finally
        {
            if (ownTemp)
                File.Delete(temp);
        }
    }

    private sealed record Patch(string Path, byte[] Before, byte[] After);
    private sealed record Original(string FileName, byte[] Bytes, string Sha256);
    private sealed record Journal(Edit[] Edits, Original[] Originals);
}
