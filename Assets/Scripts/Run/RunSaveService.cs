using System;
using System.IO;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

namespace CardCards.Run
{
    public sealed class RunSaveService
    {
        private enum ReadFailure { None, Missing, Invalid, UnsupportedVersion }

        [Serializable]
        private sealed class FormatHeader
        {
            public int formatVersion;
            public string runId;
            public string savedAtUtc;
        }

        [Serializable]
        private sealed class ActiveRunMarker
        {
            public int markerVersion = 2;
            public string runId;
            public string ignoredTerminalChecksum;
            public string ignoredTerminalBackupChecksum;
            public string checksum;
        }

        [Serializable]
        private sealed class SaveEnvelope
        {
            public int envelopeVersion = 1;
            public string payload;
            public string checksum;
            // Unity serializes ordinary nested classes inline. Explicit presence
            // bits preserve null even if JsonUtility materializes a default object.
            public bool hasBattleCheckpoint;
            public bool hasRewards;
        }

        private const long MaximumSaveBytes = 10 * 1024 * 1024;
        private readonly string directory;
        private readonly string temporaryPath;
        public string MainPath { get; }
        public string BackupPath { get; }
        public string CorruptPath { get; }
        public string LegacyV2Path { get; }
        public string TerminalPath { get; }
        public string PreviousRunPath { get; }
        public string ActivePath { get; }

        // Tests pass a fresh temporary directory. Production alone passes
        // Application.persistentDataPath; this service never chooses that path.
        public RunSaveService(string saveDirectory, string fileName = "run.json")
        {
            if (string.IsNullOrWhiteSpace(saveDirectory)) throw new ArgumentException("存档目录不能为空。", nameof(saveDirectory));
            if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName) ||
                fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new ArgumentException("存档文件名不能包含目录。", nameof(fileName));
            directory = Path.GetFullPath(saveDirectory);
            MainPath = Path.Combine(directory, fileName);
            BackupPath = MainPath + ".bak";
            CorruptPath = MainPath + ".corrupt";
            LegacyV2Path = MainPath + ".v2";
            TerminalPath = MainPath + ".terminal";
            PreviousRunPath = MainPath + ".previous";
            ActivePath = MainPath + ".active";
            temporaryPath = MainPath + ".tmp";
        }

        public bool Save(RunProgress progress, out string error)
        {
            return SaveInternal(progress, false, out error);
        }

        // The caller has explicitly confirmed abandoning the previous run. The
        // old main is archived by the same atomic replacement that installs the new one.
        public bool ReplaceWithNewRun(RunProgress progress, out string error)
        {
            if (progress == null || progress.stage != RunStage.Map || progress.completedNodeIds == null || progress.completedNodeIds.Count != 0 ||
                !string.IsNullOrEmpty(progress.currentNodeId))
            { error = "新一局必须从尚未选择路线的地图开始。"; return false; }
            return SaveInternal(progress, true, out error);
        }

        private bool SaveInternal(RunProgress progress, bool replaceRun, out string error)
        {
            if (progress == null) { error = "没有可保存的一局。"; return false; }
            if (!progress.TryValidate(out error)) return false;
            string rollbackRunId = null;
            ActiveRunMarker rollbackMarker = null;
            bool activeWritten = false;
            try
            {
                bool primaryExists = File.Exists(MainPath);
                bool primaryValid = TryRead(MainPath, out RunProgress previous, out string primaryError, out ReadFailure primaryFailure);
                bool backupExists = File.Exists(BackupPath);
                bool backupValid = TryRead(BackupPath, out RunProgress previousBackup, out string backupError, out ReadFailure backupFailure);
                if (!replaceRun && (primaryFailure == ReadFailure.UnsupportedVersion ||
                    (!primaryValid && backupFailure == ReadFailure.UnsupportedVersion)))
                { error = primaryFailure == ReadFailure.UnsupportedVersion ? primaryError : backupError; return false; }
                if (!replaceRun && (primaryExists || backupExists) && !primaryValid && !backupValid)
                {
                    error = "现有存档与备份均无法读取，已保留原文件；请通过确认后的开始新一局进行替换。";
                    return false;
                }
                bool hasTerminal = TryReadTerminal(previous == null ? progress.runId : previous.runId,
                    out RunProgress terminal, out string terminalError);
                if (!replaceRun && !hasTerminal && !string.IsNullOrEmpty(terminalError))
                { error = terminalError; return false; }
                if (hasTerminal && terminal.runId == progress.runId && !IsTerminal(progress))
                { error = "这一局已经结束，不能覆盖终局记录并重新继续。"; return false; }
                if (replaceRun && ((previous != null && previous.runId == progress.runId) ||
                    (terminal != null && terminal.runId == progress.runId)))
                { error = "新一局必须使用新的独立标识。"; return false; }
                Directory.CreateDirectory(directory);
                var snapshot = JsonUtility.FromJson<RunProgress>(JsonUtility.ToJson(progress));
                snapshot.battleCheckpoint = progress.battleCheckpoint;
                snapshot.rewards = progress.rewards;
                snapshot.savedAtUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
                byte[] bytes = Serialize(snapshot);
                if (bytes.LongLength > MaximumSaveBytes)
                {
                    error = "存档内容大小超出可读取范围，原存档保持不变。";
                    return false;
                }
                WriteFlushed(temporaryPath, bytes);
                PreserveV2(MainPath, LegacyV2Path);
                PreserveV2(BackupPath, LegacyV2Path + ".bak");
                if (replaceRun)
                {
                    // Preserve every old slot component before replacing anything.
                    ArchiveExisting(BackupPath, PreviousRunPath + ".bak");
                    ArchiveExisting(TerminalPath, PreviousRunPath + ".terminal");
                    ArchiveExisting(TerminalPath + ".bak", PreviousRunPath + ".terminal.bak");
                }
                // This small independent identity prevents recovery of an abandoned
                // run when the new main committed but its backup could not be refreshed.
                // A still-valid main wins after a failed replacement attempt.
                rollbackRunId = TryReadActiveMarker(out rollbackMarker, out _) ? rollbackMarker.runId :
                    primaryValid ? previous.runId : backupValid ? previousBackup.runId : null;
                if (replaceRun)
                    WriteActive(progress.runId, Fingerprint(TerminalPath), Fingerprint(TerminalPath + ".bak"), true);
                else WriteActive(progress.runId);
                activeWritten = true;
                // Persist the ending before replacing the main: even a failed main
                // write must not allow an older Battle backup to revive this run.
                if (IsTerminal(snapshot))
                    WriteAtomic(TerminalPath, TerminalPath + ".tmp", TerminalPath + ".bak", bytes);
                if (primaryExists)
                {
                    // Never replace a good backup with a corrupt primary during recovery.
                    // Use an explicit replacement backup on Windows Mono as well:
                    // its null-backup path can fail while removing the old primary.
                    ReplacePrimary(replaceRun ? PreviousRunPath : primaryValid ? BackupPath : CorruptPath);
                }
                else
                {
                    File.Move(temporaryPath, MainPath);
                }
                progress.savedAtUtc = snapshot.savedAtUtc;
                // The main is committed at this point. A secondary-copy failure is
                // reported as a warning, never as a failed replacement of the old run.
                string secondaryWarning = string.Empty;
                try
                {
                    if (replaceRun)
                    {
                        if (File.Exists(TerminalPath)) File.Delete(TerminalPath);
                        if (File.Exists(TerminalPath + ".bak")) File.Delete(TerminalPath + ".bak");
                    }
                }
                catch (Exception exception) when (IsExpectedFileError(exception))
                { secondaryWarning = "旧终局记录整理失败：" + DescribeFileError(exception); }
                try
                {
                    if (replaceRun || !backupValid)
                        WriteAtomic(BackupPath, BackupPath + ".tmp", BackupPath + ".replace", bytes);
                }
                catch (Exception exception) when (IsExpectedFileError(exception))
                { secondaryWarning += " 备份更新失败：" + DescribeFileError(exception); }
                error = string.IsNullOrEmpty(secondaryWarning) ? string.Empty : "主存档已保存，但" + secondaryWarning;
                return true;
            }
            catch (Exception exception) when (IsExpectedFileError(exception))
            {
                error = "保存失败：" + DescribeFileError(exception);
                if (activeWritten && !IsTerminal(progress) && rollbackRunId != null && rollbackRunId != progress.runId)
                {
                    try
                    {
                        if (rollbackMarker != null)
                            WriteActive(rollbackRunId, rollbackMarker.ignoredTerminalChecksum,
                                rollbackMarker.ignoredTerminalBackupChecksum, true);
                        else WriteActive(rollbackRunId);
                    }
                    catch (Exception rollbackError) when (IsExpectedFileError(rollbackError))
                    { error += " 当前局标识回退失败，原主档仍保留：" + DescribeFileError(rollbackError); }
                }
                return false;
            }
        }

        // A terminal recovery returns true with stage Won/Lost, never a playable
        // snapshot. A nonempty message also reports migration or backup recovery.
        // false + an empty message means no save exists. Other failures are reported.
        public bool TryLoad(out RunProgress progress, out string error)
        {
            progress = null;
            if (!File.Exists(MainPath) && !File.Exists(BackupPath) && !File.Exists(TerminalPath) && !File.Exists(TerminalPath + ".bak"))
            {
                error = string.Empty;
                return false;
            }
            bool primaryValid = TryRead(MainPath, out progress, out string primaryError, out ReadFailure primaryFailure);
            if (primaryFailure == ReadFailure.UnsupportedVersion)
            { progress = null; error = primaryError; return false; }
            bool activeValid = TryReadActive(out string activeRunId, out string activeError);
            string expectedRunId = primaryValid ? progress.runId : activeValid ? activeRunId : null;
            bool terminalValid = TryReadTerminal(expectedRunId, out RunProgress terminal, out string terminalError);
            if (!terminalValid && !string.IsNullOrEmpty(terminalError))
            { progress = null; error = terminalError; return false; }
            if (primaryValid)
            {
                if (terminalValid && terminal.runId == progress.runId)
                {
                    bool neededRecovery = !IsTerminal(progress);
                    progress = terminal;
                    error = neededRecovery ? "已恢复本局终局记录；这一局已经结束，不能从旧进度继续。" : terminalError;
                    return true;
                }
                error = RestoreMessage(progress, primaryError);
                return true;
            }
            bool backupValid = TryRead(BackupPath, out progress, out string backupError, out ReadFailure backupFailure);
            if (backupFailure == ReadFailure.UnsupportedVersion)
            { progress = null; error = backupError; return false; }
            if (!activeValid && !string.IsNullOrEmpty(activeError))
            { progress = null; error = activeError; return false; }
            if (terminalValid && ((activeValid && terminal.runId == activeRunId) ||
                (!activeValid && backupValid && terminal.runId == progress.runId)))
            {
                progress = terminal;
                error = "主存档无法读取，已恢复本局终局记录；这一局已经结束，不能从旧备份继续。";
                return true;
            }
            if (backupValid && (!activeValid || progress.runId == activeRunId))
            {
                error = "主存档无法读取，已回退备份。原因：" + primaryError +
                        " " + RestoreMessage(progress, backupError);
                return true;
            }
            progress = null;
            if (activeValid && (backupValid || terminalValid))
            { error = "当前局主存档无法读取；现存备份或终局属于其他旧局，已阻止恢复被放弃的旅程，原文件已保留。"; return false; }
            error = "存档与备份均无法读取，原文件已保留。主档：" + primaryError + " 备份：" + backupError;
            return false;
        }

        // Only the exact files derived from this instance's directory/name are removed.
        // No recursive directory operation, wildcard, or unrelated file is used.
        public bool Delete(out string error)
        {
            try
            {
                if (File.Exists(MainPath)) File.Delete(MainPath);
                if (File.Exists(BackupPath)) File.Delete(BackupPath);
                if (File.Exists(CorruptPath)) File.Delete(CorruptPath);
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                foreach (string path in new[] { LegacyV2Path, LegacyV2Path + ".bak", TerminalPath,
                    TerminalPath + ".tmp", TerminalPath + ".bak", PreviousRunPath, PreviousRunPath + ".bak",
                    PreviousRunPath + ".terminal", PreviousRunPath + ".terminal.bak", BackupPath + ".tmp", BackupPath + ".replace" })
                    if (File.Exists(path)) File.Delete(path);
                foreach (string path in new[] { ActivePath, ActivePath + ".tmp", ActivePath + ".bak" })
                    if (File.Exists(path)) File.Delete(path);
                error = string.Empty;
                return true;
            }
            catch (Exception exception) when (IsExpectedFileError(exception))
            {
                error = "清除本局存档失败：" + exception.Message;
                return false;
            }
        }

        private void ReplacePrimary(string replacementBackupPath)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    File.Replace(temporaryPath, MainPath, replacementBackupPath);
                    return;
                }
                catch (IOException exception) when (attempt < 2 && IsTransientReplaceError(exception) &&
                    File.Exists(temporaryPath) && File.Exists(MainPath))
                {
                    // A short sharing/locking failure must not trigger delete-and-move:
                    // retain atomic replacement and the last readable save/backup.
                    Thread.Sleep(20 * (attempt + 1));
                }
            }
        }

        private static bool IsTransientReplaceError(IOException exception)
        {
            int code = exception.HResult & 0xffff;
            // Win32 sharing violation, lock violation, unable to remove replaced file.
            return code == 32 || code == 33 || code == 1175;
        }

        private static string DescribeFileError(Exception exception)
        {
            return exception.Message + "（" + exception.GetType().Name + ", 0x" + exception.HResult.ToString("X8") + "）";
        }

        private static bool TryRead(string path, out RunProgress progress, out string error, out ReadFailure failure)
        {
            progress = null;
            failure = ReadFailure.Invalid;
            try
            {
                if (!File.Exists(path)) { error = "文件不存在。"; failure = ReadFailure.Missing; return false; }
                if (new FileInfo(path).Length > MaximumSaveBytes) { error = "文件大小超出有效存档范围。"; return false; }
                SaveEnvelope envelope = JsonUtility.FromJson<SaveEnvelope>(File.ReadAllText(path, Encoding.UTF8));
                if (envelope != null && envelope.envelopeVersion != 1)
                { error = "存档版本不兼容：封装版本 " + envelope.envelopeVersion + "，原文件已保留。"; failure = ReadFailure.UnsupportedVersion; return false; }
                if (envelope == null || string.IsNullOrEmpty(envelope.payload) ||
                    string.IsNullOrEmpty(envelope.checksum))
                { error = "存档封装或版本无效。"; return false; }
                if (!string.Equals(Hash(envelope.payload, envelope.hasBattleCheckpoint, envelope.hasRewards),
                    envelope.checksum, StringComparison.Ordinal))
                { error = "存档完整性校验失败。"; return false; }
                FormatHeader header = JsonUtility.FromJson<FormatHeader>(envelope.payload);
                if (header == null || (header.formatVersion != 2 && header.formatVersion != RunProgress.CurrentFormatVersion))
                { error = "存档版本不兼容：内容版本 " + (header == null ? 0 : header.formatVersion) + "，原文件已保留。"; failure = ReadFailure.UnsupportedVersion; return false; }
                progress = JsonUtility.FromJson<RunProgress>(envelope.payload);
                if (progress == null) { error = "存档内容为空。"; return false; }
                if (!envelope.hasBattleCheckpoint) progress.battleCheckpoint = null;
                if (!envelope.hasRewards) progress.rewards = null;
                bool migrated = header.formatVersion == 2;
                if (migrated)
                {
                    // A deterministic ID makes the v2 primary and its earlier
                    // backup refer to the same run after either one is migrated.
                    byte[] identity;
                    using (SHA256 algorithm = SHA256.Create())
                        identity = algorithm.ComputeHash(Encoding.UTF8.GetBytes(JsonUtility.ToJson(progress.map)));
                    var guidBytes = new byte[16];
                    Array.Copy(identity, guidBytes, guidBytes.Length);
                    progress.runId = new Guid(guidBytes).ToString("N");
                    progress.savedAtUtc = File.GetLastWriteTimeUtc(path).ToString("O", CultureInfo.InvariantCulture);
                    progress.playedSeconds = 0;
                    progress.formatVersion = RunProgress.CurrentFormatVersion;
                }
                else
                {
                    // Missing fields must not be filled by field initializers when
                    // reading a damaged v3 file.
                    progress.runId = header.runId;
                    progress.savedAtUtc = header.savedAtUtc;
                }
                if (!progress.TryValidate(out error)) { progress = null; return false; }
                failure = ReadFailure.None;
                error = migrated ? "已读取版本 2 存档；首次保存时会保留原档并升级为版本 3。" : string.Empty;
                return true;
            }
            catch (Exception exception) when (IsExpectedFileError(exception))
            {
                progress = null;
                error = exception.Message;
                return false;
            }
        }

        private static bool IsTerminal(RunProgress progress) => progress.stage == RunStage.Won || progress.stage == RunStage.Lost;

        private bool TryReadTerminal(string expectedRunId, out RunProgress terminal, out string error)
        {
            bool valid = TryReadTerminalFile(TerminalPath, expectedRunId, out terminal, out string detail, out ReadFailure failure);
            if (failure == ReadFailure.UnsupportedVersion)
            { error = detail; return false; }
            if (valid && !IsTerminal(terminal))
            { terminal = null; error = "终局记录内容无效，已阻止恢复旧进度；原文件已保留。"; return false; }
            if (valid && (expectedRunId == null || terminal.runId == expectedRunId))
            { error = string.Empty; return true; }
            bool backupValid = TryReadTerminalFile(TerminalPath + ".bak", expectedRunId,
                out RunProgress backup, out string backupDetail, out ReadFailure backupFailure);
            if (backupFailure == ReadFailure.UnsupportedVersion)
            { terminal = null; error = backupDetail; return false; }
            if (backupValid && IsTerminal(backup) && expectedRunId != null && backup.runId == expectedRunId)
            { terminal = backup; error = "终局主记录无法读取，已恢复同局终局备份。"; return true; }
            if (valid)
            { error = string.Empty; return true; }
            if (failure != ReadFailure.Missing ||
                (backupFailure != ReadFailure.Missing && !backupValid))
            {
                terminal = null;
                error = "终局记录无法读取，已阻止恢复旧进度；原文件已保留。" + detail;
                return false;
            }
            error = string.Empty;
            return false;
        }

        private bool TryReadTerminalFile(string path, string expectedRunId, out RunProgress progress,
            out string error, out ReadFailure failure)
        {
            if (expectedRunId != null && TryReadActiveMarker(out ActiveRunMarker marker, out _) &&
                marker.runId == expectedRunId &&
                (!string.IsNullOrEmpty(marker.ignoredTerminalChecksum) || !string.IsNullOrEmpty(marker.ignoredTerminalBackupChecksum)))
            {
                try
                {
                    string fingerprint = Fingerprint(path);
                    if (!string.IsNullOrEmpty(fingerprint) &&
                        (fingerprint == marker.ignoredTerminalChecksum || fingerprint == marker.ignoredTerminalBackupChecksum))
                    {
                        // Only exact bytes archived by the confirmed new-run
                        // transaction may be ignored. A new ending is still checked.
                        progress = null; error = string.Empty; failure = ReadFailure.Missing; return false;
                    }
                }
                catch (Exception exception) when (IsExpectedFileError(exception)) { }
            }
            return TryRead(path, out progress, out error, out failure);
        }

        private void WriteActive(string runId, string ignoredTerminal = null, string ignoredBackup = null, bool replaceIgnored = false)
        {
            if (!replaceIgnored && TryReadActive(out string currentId, out _) && currentId == runId) return;
            var marker = new ActiveRunMarker
            {
                runId = runId, ignoredTerminalChecksum = ignoredTerminal ?? string.Empty,
                ignoredTerminalBackupChecksum = ignoredBackup ?? string.Empty
            };
            marker.checksum = ActiveChecksum(marker);
            byte[] bytes = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(marker));
            WriteAtomic(ActivePath, ActivePath + ".tmp", ActivePath + ".bak", bytes);
        }

        private bool TryReadActive(out string runId, out string error)
        {
            bool valid = TryReadActiveMarker(out ActiveRunMarker marker, out error);
            runId = valid ? marker.runId : null;
            return valid;
        }

        private bool TryReadActiveMarker(out ActiveRunMarker marker, out string error)
        {
            marker = null;
            if (!File.Exists(ActivePath)) { error = string.Empty; return false; }
            try
            {
                if (new FileInfo(ActivePath).Length > 4096)
                { error = "当前局标识损坏，已阻止回退旧局；原文件已保留。"; return false; }
                marker = JsonUtility.FromJson<ActiveRunMarker>(File.ReadAllText(ActivePath, Encoding.UTF8));
                if (marker == null || (marker.markerVersion != 1 && marker.markerVersion != 2) ||
                    !Guid.TryParseExact(marker.runId, "N", out _) ||
                    !string.Equals(marker.checksum, ActiveChecksum(marker), StringComparison.Ordinal))
                { marker = null; error = "当前局标识损坏或版本不支持，已阻止回退旧局；原文件已保留。"; return false; }
                error = string.Empty; return true;
            }
            catch (Exception exception) when (IsExpectedFileError(exception))
            { marker = null; error = "当前局标识无法读取，已阻止回退旧局：" + exception.Message; return false; }
        }

        private static string ActiveChecksum(ActiveRunMarker marker) => marker.markerVersion == 1
            ? Hash(marker.runId, false, false)
            : Hash("active2\n" + marker.runId + "\n" + (marker.ignoredTerminalChecksum ?? string.Empty) + "\n" +
                (marker.ignoredTerminalBackupChecksum ?? string.Empty), false, false);

        private static string Fingerprint(string path)
        {
            if (!File.Exists(path)) return string.Empty;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (SHA256 algorithm = SHA256.Create())
                return Convert.ToBase64String(algorithm.ComputeHash(stream));
        }

        private static string RestoreMessage(RunProgress progress, string detail)
        {
            string checkpoint = progress.RestoreBattleCheckpoint() ? "已恢复最近一次战前整备，地图和已生成奖励保持不变。" : string.Empty;
            return string.IsNullOrEmpty(detail) ? checkpoint : detail + " " + checkpoint;
        }

        private static byte[] Serialize(RunProgress progress)
        {
            string payload = JsonUtility.ToJson(progress);
            bool checkpoint = progress.battleCheckpoint != null;
            bool rewards = progress.rewards != null;
            return new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(new SaveEnvelope
            {
                payload = payload, hasBattleCheckpoint = checkpoint, hasRewards = rewards,
                checksum = Hash(payload, checkpoint, rewards)
            }, true));
        }

        private static void WriteFlushed(string path, byte[] bytes)
        {
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }

        private static void WriteAtomic(string path, string temporary, string replacementBackup, byte[] bytes)
        {
            WriteFlushed(temporary, bytes);
            if (File.Exists(path)) File.Replace(temporary, path, replacementBackup);
            else File.Move(temporary, path);
        }

        private static void ArchiveExisting(string source, string archive)
        {
            if (File.Exists(source)) File.Copy(source, archive, true);
        }

        private static void PreserveV2(string source, string archive)
        {
            if (!File.Exists(source) || File.Exists(archive)) return;
            if (!TryRead(source, out _, out _, out _)) return;
            SaveEnvelope envelope = JsonUtility.FromJson<SaveEnvelope>(File.ReadAllText(source, Encoding.UTF8));
            if (JsonUtility.FromJson<FormatHeader>(envelope.payload).formatVersion == 2)
                File.Copy(source, archive, false);
        }

        private static string Hash(string payload, bool hasCheckpoint, bool hasRewards)
        {
            // The presence flags are part of the integrity check as well.
            string canonical = "1\n" + (hasCheckpoint ? "1" : "0") + (hasRewards ? "1" : "0") + "\n" + payload;
            using (SHA256 algorithm = SHA256.Create())
                return Convert.ToBase64String(algorithm.ComputeHash(Encoding.UTF8.GetBytes(canonical)));
        }

        private static bool IsExpectedFileError(Exception exception)
        {
            return exception is IOException || exception is UnauthorizedAccessException ||
                   exception is ArgumentException || exception is NotSupportedException ||
                   exception is System.Security.SecurityException || exception is CryptographicException;
        }
    }
}
