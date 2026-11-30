using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

namespace CardCards.Run
{
    public sealed class RunSaveService
    {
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
            temporaryPath = MainPath + ".tmp";
        }

        public bool Save(RunProgress progress, out string error)
        {
            if (progress == null) { error = "没有可保存的一局。"; return false; }
            if (!progress.TryValidate(out error)) return false;
            try
            {
                bool primaryExists = File.Exists(MainPath);
                bool primaryValid = primaryExists && TryRead(MainPath, out _, out _);
                bool backupExists = File.Exists(BackupPath);
                bool backupValid = backupExists && TryRead(BackupPath, out _, out _);
                if ((primaryExists || backupExists) && !primaryValid && !backupValid)
                {
                    error = "现有存档与备份均无法读取，已保留原文件。开始新一局前请明确清除旧存档。";
                    return false;
                }
                Directory.CreateDirectory(directory);
                string payload = JsonUtility.ToJson(progress);
                bool hasCheckpoint = progress.battleCheckpoint != null;
                bool hasRewards = progress.rewards != null;
                string serialized = JsonUtility.ToJson(new SaveEnvelope
                {
                    payload = payload,
                    hasBattleCheckpoint = hasCheckpoint,
                    hasRewards = hasRewards,
                    checksum = Hash(payload, hasCheckpoint, hasRewards)
                }, true);
                byte[] bytes = new UTF8Encoding(false).GetBytes(serialized);
                if (bytes.LongLength > MaximumSaveBytes)
                {
                    error = "存档内容大小超出可读取范围，原存档保持不变。";
                    return false;
                }
                using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (primaryExists)
                {
                    // Never replace a good backup with a corrupt primary during recovery.
                    // Use an explicit replacement backup on Windows Mono as well:
                    // its null-backup path can fail while removing the old primary.
                    ReplacePrimary(primaryValid ? BackupPath : CorruptPath);
                }
                else
                {
                    File.Move(temporaryPath, MainPath);
                    if (!backupValid) File.Copy(MainPath, BackupPath, true);
                }
                error = string.Empty;
                return true;
            }
            catch (Exception exception) when (IsExpectedFileError(exception))
            {
                error = "保存失败：" + DescribeFileError(exception);
                return false;
            }
        }

        // true + a nonempty message means a successful backup/checkpoint recovery.
        // false + an empty message means no save exists. Other failures are reported.
        public bool TryLoad(out RunProgress progress, out string error)
        {
            progress = null;
            if (!File.Exists(MainPath) && !File.Exists(BackupPath))
            {
                error = string.Empty;
                return false;
            }
            if (TryRead(MainPath, out progress, out string primaryError))
            {
                error = progress.RestoreBattleCheckpoint() ? "已恢复最近一次战前整备，地图和已生成奖励保持不变。" : string.Empty;
                return true;
            }
            if (TryRead(BackupPath, out progress, out string backupError))
            {
                bool restoredBattle = progress.RestoreBattleCheckpoint();
                error = "主存档无法读取，已回退备份。原因：" + primaryError +
                        (restoredBattle ? " 已恢复最近一次战前整备。" : string.Empty);
                return true;
            }
            progress = null;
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

        private static bool TryRead(string path, out RunProgress progress, out string error)
        {
            progress = null;
            try
            {
                if (!File.Exists(path)) { error = "文件不存在。"; return false; }
                if (new FileInfo(path).Length > MaximumSaveBytes) { error = "文件大小超出有效存档范围。"; return false; }
                SaveEnvelope envelope = JsonUtility.FromJson<SaveEnvelope>(File.ReadAllText(path, Encoding.UTF8));
                if (envelope == null || envelope.envelopeVersion != 1 || string.IsNullOrEmpty(envelope.payload) ||
                    string.IsNullOrEmpty(envelope.checksum))
                { error = "存档封装或版本无效。"; return false; }
                if (!string.Equals(Hash(envelope.payload, envelope.hasBattleCheckpoint, envelope.hasRewards),
                    envelope.checksum, StringComparison.Ordinal))
                { error = "存档完整性校验失败。"; return false; }
                progress = JsonUtility.FromJson<RunProgress>(envelope.payload);
                if (progress == null) { error = "存档内容为空。"; return false; }
                if (!envelope.hasBattleCheckpoint) progress.battleCheckpoint = null;
                if (!envelope.hasRewards) progress.rewards = null;
                if (!progress.TryValidate(out error)) { progress = null; return false; }
                return true;
            }
            catch (Exception exception) when (IsExpectedFileError(exception))
            {
                progress = null;
                error = exception.Message;
                return false;
            }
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
