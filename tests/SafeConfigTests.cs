using System.Text;
using System.Text.Json;

namespace FramePilot;

public static class SafeConfigTests
{
    public static void Run()
    {
        RoundTrip();
        AvatarRoundTrip();
        GuardStopsApplyAndRestore();
        GuardAllowsAutomaticRollback();
        FileChangeAfterGuardIsDetected();
        InvalidPlanLeavesFilesUntouched();
        FailedSecondWriteRollsBackFirst();
        RestoreRecoversPartialApplicationAndRefusesConflict();
        InvalidJournalLeavesFilesUntouched();
        UniqueKeysAndCommentParsing();
        BackupsAreIsolatedByConfigPath();
    }

    private static void RoundTrip()
    {
        RunInTemporaryDirectory(fixture =>
        {
            byte[] originalVideo = File.ReadAllBytes(fixture.Video);
            byte[] originalMachine = File.ReadAllBytes(fixture.Machine);
            fixture.Config.Apply([new("cs2_video.txt", "setting.mat_vsync", "1", "0"),
                new("cs2_machine_convars.vcfg", "fps_max", "400", "1000")]);

            Require(fixture.Config.HasBackup, "Expected active backup");
            Require(File.ReadAllBytes(fixture.Video).AsSpan().SequenceEqual(
                ReplaceAscii(originalVideo, "\"setting.mat_vsync\" \"1\"", "\"setting.mat_vsync\" \"0\"")),
                "Application changed unrelated bytes");

            ExpectFailure(() => fixture.Config.Apply([new("cs2_video.txt", "setting.msaa_samples", "8", "4")]));

            // Emulate changes made to unrelated settings by the game after the apply.
            byte[] userVideo = ReplaceAscii(File.ReadAllBytes(fixture.Video), "\"note\" \"a", "\"note\" \"b");
            File.WriteAllBytes(fixture.Video, userVideo);
            new SafeConfig(fixture.ConfigPath, fixture.Storage).Restore();
            Require(!fixture.Config.HasBackup, "Expected recovery journal to be closed");
            Require(File.ReadAllBytes(fixture.Video).AsSpan().SequenceEqual(
                ReplaceAscii(originalVideo, "\"note\" \"a", "\"note\" \"b")),
                "Recovery lost user bytes");
            Require(File.ReadAllBytes(fixture.Machine).AsSpan().SequenceEqual(originalMachine),
                "Machine config did not return to original");
        });
    }

    private static void AvatarRoundTrip()
    {
        RunInTemporaryDirectory(fixture =>
        {
            foreach (var (before, after) in new[] { ("true", "false"), ("1", "0") })
            {
                File.WriteAllText(fixture.Machine, $"\"config\" {{\n\"convars\" {{\n\"fps_max\" \"400\"\n\"cl_allow_animated_avatars\" \"{before}\"\n}} }}\n");
                byte[] initial = File.ReadAllBytes(fixture.Machine);
                ExpectFailure(() => fixture.Config.Apply([new("cs2_machine_convars.vcfg", "cl_allow_animated_avatars", before, "2")]));
                ExpectFailure(() => fixture.Config.Apply([new("cs2_user_convars_0_slot0.vcfg", "cl_allow_animated_avatars", before, after)]));
                Edit[] plan = [new("cs2_video.txt", "setting.mat_vsync", "1", "0"),
                    new("cs2_video.txt", "setting.msaa_samples", "8", "4"),
                    new("cs2_machine_convars.vcfg", "fps_max", "400", "1000"),
                    new("cs2_machine_convars.vcfg", "cl_allow_animated_avatars", before, after)];
                fixture.Config.Apply(plan);
                Require(fixture.Config.ReadBackupEdits().SequenceEqual(plan), "Backup reader returned different edits");
                Require(File.ReadAllText(fixture.Machine).Contains($"\"cl_allow_animated_avatars\" \"{after}\""),
                    "Avatar setting not changed");
                fixture.Config.Restore();
                Require(File.ReadAllBytes(fixture.Machine).AsSpan().SequenceEqual(initial), "Avatar backup did not restore the original bytes");
            }
        });
    }

    private static void GuardStopsApplyAndRestore()
    {
        RunInTemporaryDirectory(fixture =>
        {
            byte[] video = File.ReadAllBytes(fixture.Video);
            byte[] machine = File.ReadAllBytes(fixture.Machine);
            int attempts = 0;
            bool canWrite = true;
            var guarded = new SafeConfig(fixture.ConfigPath, fixture.Storage)
            {
                BeforeConfigWrite = () =>
                {
                    if (++attempts == 3)
                        canWrite = false;
                    if (!canWrite)
                        throw new InvalidOperationException("Game started");
                }
            };
            Edit[] plan = [new("cs2_video.txt", "setting.mat_vsync", "1", "0"),
                new("cs2_machine_convars.vcfg", "fps_max", "400", "1000")];
            ExpectFailure(() => guarded.Apply(plan));
            Require(attempts == 4, "Guard must run on both attempted writes and the attempted rollback");
            Require(!File.ReadAllBytes(fixture.Video).AsSpan().SequenceEqual(video), "First edit was never written");
            Require(File.ReadAllBytes(fixture.Machine).AsSpan().SequenceEqual(machine), "Guarded machine config changed");
            Require(guarded.ReadBackupEdits().SequenceEqual(plan), "Retained backup lost the planned edits");
            Require(attempts == 4, "Reading the backup invoked the write guard");
            ExpectFailure(guarded.Restore);
            Require(attempts == 5 && guarded.HasBackup, "Blocked restore removed the journal");
            Require(Directory.GetFiles(fixture.ConfigPath, ".framepilot-*.tmp").Length == 0, "Failed writes left temporary files");

            canWrite = true;
            guarded.Restore();
            Require(attempts == 7 && !guarded.HasBackup, "Retry did not finish restoring");
            Require(File.ReadAllBytes(fixture.Video).AsSpan().SequenceEqual(video), "Retry failed to restore first file");
            ExpectFailure(() => guarded.ReadBackupEdits());
        });
    }

    private static void GuardAllowsAutomaticRollback()
    {
        RunInTemporaryDirectory(fixture =>
        {
            byte[] video = File.ReadAllBytes(fixture.Video);
            int attempts = 0;
            var guarded = new SafeConfig(fixture.ConfigPath, fixture.Storage)
            {
                BeforeConfigWrite = () =>
                {
                    if (++attempts == 3)
                        throw new InvalidOperationException("Temporary write rejection");
                }
            };
            ExpectFailure(() => guarded.Apply([new("cs2_video.txt", "setting.mat_vsync", "1", "0"),
                new("cs2_machine_convars.vcfg", "fps_max", "400", "1000")]));
            Require(attempts == 5 && !guarded.HasBackup, "Automatic rollback did not finish");
            Require(File.ReadAllBytes(fixture.Video).AsSpan().SequenceEqual(video), "Automatic rollback did not restore first file");
        });
    }

    private static void FileChangeAfterGuardIsDetected()
    {
        RunInTemporaryDirectory(fixture =>
        {
            var updated = ReplaceAscii(File.ReadAllBytes(fixture.Video), "\"note\" \"a", "\"note\" \"b");
            var guarded = new SafeConfig(fixture.ConfigPath, fixture.Storage)
            {
                BeforeConfigWrite = () => File.WriteAllBytes(fixture.Video, updated)
            };
            ExpectFailure(() => guarded.Apply([new("cs2_video.txt", "setting.mat_vsync", "1", "0")]));
            Require(File.ReadAllBytes(fixture.Video).AsSpan().SequenceEqual(updated), "Replacement overwrote a concurrent edit");
            Require(!guarded.HasBackup, "Journal stayed active after an untouched configuration was verified");
        });
    }

    private static void InvalidPlanLeavesFilesUntouched()
    {
        RunInTemporaryDirectory(fixture =>
        {
            byte[] before = File.ReadAllBytes(fixture.Video);
            ExpectFailure(() => fixture.Config.Apply([new("cs2_video.txt", "setting.mat_vsync", "1", "0"),
                new("cs2_machine_convars.vcfg", "fps_max", "4000", "1000")]));
            ExpectFailure(() => fixture.Config.Apply([new("..\\cs2_video.txt", "setting.mat_vsync", "1", "0")]));
            ExpectFailure(() => fixture.Config.Apply([new("cs2_video.txt", "setting.msaa_samples", "8", "999")]));
            ExpectFailure(() => fixture.Config.Apply([new("cs2_video.txt", "setting.mat_vsync", "1", "0"),
                new("cs2_video.txt", "setting.mat_vsync", "1", "0")]));
            Require(File.ReadAllBytes(fixture.Video).AsSpan().SequenceEqual(before), "Validation wrote live settings");
            Require(!fixture.Config.HasBackup, "Validation created a recovery journal");
        });
    }

    private static void RestoreRecoversPartialApplicationAndRefusesConflict()
    {
        RunInTemporaryDirectory(fixture =>
        {
            byte[] originalMachine = File.ReadAllBytes(fixture.Machine);
            byte[] originalVideo = File.ReadAllBytes(fixture.Video);
            fixture.Config.Apply([new("cs2_video.txt", "setting.msaa_samples", "8", "4"),
                new("cs2_machine_convars.vcfg", "fps_max", "400", "1000")]);
            byte[] appliedMachine = File.ReadAllBytes(fixture.Machine);

            File.WriteAllBytes(fixture.Machine, ReplaceAscii(appliedMachine, "\"1000\"", "\"250\""));
            ExpectFailure(fixture.Config.Restore);
            Require(fixture.Config.HasBackup, "Conflict removed recovery journal");
            Require(!File.ReadAllBytes(fixture.Video).AsSpan().SequenceEqual(originalVideo),
                "Recovery wrote one config before detecting a conflict in another");

            // The second file is still at its pre-apply value, as after an interrupted transaction.
            File.WriteAllBytes(fixture.Machine, originalMachine);
            fixture.Config.Restore();
            Require(!fixture.Config.HasBackup, "Partial recovery left a journal");
            Require(File.ReadAllBytes(fixture.Video).AsSpan().SequenceEqual(originalVideo),
                "Partial recovery did not restore first file");
        });
    }

    private static void FailedSecondWriteRollsBackFirst()
    {
        if (!OperatingSystem.IsWindows())
            return;

        RunInTemporaryDirectory(fixture =>
        {
            byte[] video = File.ReadAllBytes(fixture.Video);
            byte[] machine = File.ReadAllBytes(fixture.Machine);
            using var handle = new FileStream(fixture.Machine, FileMode.Open, FileAccess.Read, FileShare.Read);
            ExpectFailure(() => fixture.Config.Apply([new("cs2_video.txt", "setting.mat_vsync", "1", "0"),
                new("cs2_machine_convars.vcfg", "fps_max", "400", "1000")]));
            Require(File.ReadAllBytes(fixture.Video).AsSpan().SequenceEqual(video), "First write was not rolled back");
            Require(File.ReadAllBytes(fixture.Machine).AsSpan().SequenceEqual(machine), "Locked file changed");
            Require(!fixture.Config.HasBackup, "Complete rollback left the journal active");
        });
    }

    private static void InvalidJournalLeavesFilesUntouched()
    {
        RunInTemporaryDirectory(fixture =>
        {
            fixture.Config.Apply([new("cs2_video.txt", "setting.mat_vsync", "1", "0")]);
            var journal = Directory.GetFiles(fixture.Storage, "backup.json", SearchOption.AllDirectories).Single();
            string json = File.ReadAllText(journal);
            byte[] applied = File.ReadAllBytes(fixture.Video);

            using (var document = JsonDocument.Parse(json))
            {
                // Replace just the intended old value and keep the original bytes and checksum.
                var tampered = json.Replace("\"Before\":\"1\"", "\"Before\":\"2\"", StringComparison.Ordinal);
                Require(tampered != json, "Journal fixture did not change");
                File.WriteAllText(journal, tampered);
            }

            ExpectFailure(() => fixture.Config.ReadBackupEdits());
            ExpectFailure(fixture.Config.Restore);
            Require(File.ReadAllBytes(fixture.Video).AsSpan().SequenceEqual(applied), "Invalid journal wrote live settings");
            Require(fixture.Config.HasBackup, "Invalid journal was removed");
            File.WriteAllText(journal, json);
            fixture.Config.Restore();
        });
    }

    private static void UniqueKeysAndCommentParsing()
    {
        RunInTemporaryDirectory(fixture =>
        {
            File.WriteAllText(fixture.Video, "\"video.cfg\" {\r\n// \"setting.mat_vsync\" \"0\"\r\n" +
                "\"other\" \"setting.mat_vsync\"\r\n\"setting.mat_vsync\" \"1\"\r\n}\r\n");
            byte[] before = File.ReadAllBytes(fixture.Video);
            fixture.Config.Apply([new("cs2_video.txt", "setting.mat_vsync", "1", "0")]);
            fixture.Config.Restore();
            Require(File.ReadAllBytes(fixture.Video).AsSpan().SequenceEqual(before), "Comment or value was patched");

            File.WriteAllText(fixture.Video, "\"video.cfg\" { \"setting.mat_vsync\" \"1\"\r\n" +
                "\"SETTING.MAT_VSYNC\" \"1\" }");
            ExpectFailure(() => fixture.Config.Apply([new("cs2_video.txt", "setting.mat_vsync", "1", "0")]));
            Require(!fixture.Config.HasBackup, "Duplicate keys produced a journal");
        });
    }

    private static byte[] ReplaceAscii(byte[] bytes, string before, string after) =>
        Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(bytes).Replace(before, after, StringComparison.Ordinal));

    private static void BackupsAreIsolatedByConfigPath()
    {
        RunInTemporaryDirectory(fixture =>
        {
            string secondPath = Directory.CreateDirectory(Path.Combine(fixture.ConfigPath, "second")).FullName;
            File.Copy(fixture.Video, Path.Combine(secondPath, "cs2_video.txt"));
            var second = new SafeConfig(secondPath, fixture.Storage);
            fixture.Config.Apply([new("cs2_video.txt", "setting.mat_vsync", "1", "0")]);
            Require(!second.HasBackup, "Different profile reused an active journal");
            second.Apply([new("cs2_video.txt", "setting.msaa_samples", "8", "4")]);
            second.Restore();
            Require(fixture.Config.HasBackup, "Restoring one profile affected another journal");
            fixture.Config.Restore();
        });
    }

    private static void RunInTemporaryDirectory(Action<Fixture> test)
    {
        string root = Directory.CreateTempSubdirectory("framepilot-tests-").FullName;
        try
        {
            string config = Directory.CreateDirectory(Path.Combine(root, "configs")).FullName;
            string storage = Path.Combine(root, "storage");
            string video = Path.Combine(config, "cs2_video.txt");
            string machine = Path.Combine(config, "cs2_machine_convars.vcfg");
            File.WriteAllText(video, "\"video.cfg\"\r\n{\r\n\t\"setting.msaa_samples\" \"8\"\r\n" +
                "\t\"setting.mat_vsync\" \"1\"\r\n\t\"note\" \"a значение\"\r\n}\r\n", new UTF8Encoding(true));
            File.WriteAllText(machine, "\"config\" {\n\"convars\" {\n\"fps_max\" \"400\"\n} }\n");
            test(new Fixture(config, storage, video, machine, new SafeConfig(config, storage)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void ExpectFailure(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or IOException)
        {
            return;
        }

        throw new Exception("Expected rejection");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private sealed record Fixture(string ConfigPath, string Storage, string Video, string Machine, SafeConfig Config);
}
