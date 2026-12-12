using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LunarEscape.Editor
{
    // Keep the original FBX and textures private. Only the editor needs Git.
    internal static class SyncEricCommander
    {
        const string Version = "unity-v1";
        const string Repository = "Micheal668/VR_game-Eric001.git";
        const string Template = "Models/Eric001/UnityImport/Eric001";
        const string Target = ImportEricCommander.Root;
        const string SessionKey = "LunarEscape.Eric001." + Version;
        const string Menu = "Lunar Escape/Eric 001/Sync Original Model";

        static readonly (string path, string hash)[] Assets =
        {
            ("rp_eric_rigged_001_u3d.fbx", "077AC01D17B78CE99FC1BE2F383268BA1733AE71EEC6D1FF4577B84968C7B9C7"),
            ("tex/rp_eric_rigged_001_dif.jpg", "586CA7AA7ACDD4A66258045553D434D9CB52F45C6F49A992D897C3FD4705AC2E"),
            ("tex/rp_eric_rigged_001_norm.jpg", "9EBC1C277550EAD990B62F1C9EA4BA84E79A1A771ECE642D2AF0FB5C09E47C8F")
        };
        static readonly string[] Settings =
        {
            ".meta", "/tex.meta", "/Eric 001.mat.meta", "/Eric 001.mat"
        };

        [InitializeOnLoadMethod]
        static void OnLoad()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess() || SessionState.GetBool(SessionKey, false)) return;
            SessionState.SetBool(SessionKey, true);
            EditorApplication.delayCall += () => Restore(false);
        }

        [MenuItem(Menu)]
        public static void Retry() => Restore(!Application.isBatchMode);

        static void Restore(bool interactive)
        {
            bool Missing(string path) => !File.Exists(Target + "/" + path);
            var needed = Assets.Where(a => Missing(a.path)).ToArray();
            if (needed.Length == 0 && Assets.All(a => !Missing(a.path + ".meta"))
                && Settings.All(s => File.Exists(Target + s))) return;
            try
            {
                string cache = needed.Length == 0 ? null : GetVerifiedSource(interactive);

                // Install the original GUIDs in the same refresh as the files. Never overwrite local edits.
                Directory.CreateDirectory(Target + "/tex");
                foreach (string suffix in Settings) CopyMissing(Template + suffix, Target + suffix);
                foreach (var asset in Assets)
                    CopyMissing(Template + "/" + asset.path + ".meta", Target + "/" + asset.path + ".meta");
                foreach (var asset in needed) CopyMissing(cache + "/" + asset.path, Target + "/" + asset.path);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                Debug.Log("Eric 001 原版指挥官已同步。");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Eric 001 未同步。{ex.Message} 可通过 {Menu} 重试。");
            }
        }

        static void CopyMissing(string source, string destination)
        {
            if (!File.Exists(destination)) File.Copy(source, destination);
        }

        static string GetVerifiedSource(bool interactive)
        {
            string cache = "Library/Eric001/" + Version;
            if (Verified(cache)) return cache;
            // An interrupted download must not block the next attempt or overwrite a working copy.
            if (Directory.Exists(cache)) cache = FileUtil.GetUniqueTempPathInProject();
            Directory.CreateDirectory(Path.GetDirectoryName(cache));
            if (!Clone(cache, interactive))
                throw new IOException("请确认 Git 已登录有权访问模型仓库的 GitHub 账号。");
            if (!Verified(cache)) throw new InvalidDataException("原版模型或贴图未通过校验。");
            return cache;
        }

        static bool Verified(string directory)
        {
            using var sha = SHA256.Create();
            foreach (var asset in Assets)
            {
                string path = directory + "/" + asset.path;
                if (!File.Exists(path)) return false;
                using var stream = File.OpenRead(path);
                if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") != asset.hash) return false;
            }
            return true;
        }

        static bool Clone(string cache, bool interactive)
        {
            // Match SSH checkouts without forwarding credentials or using a URL supplied by the checkout.
            bool ssh = File.Exists(".git/config") && File.ReadLines(".git/config").Any(line =>
                line.TrimStart().StartsWith("url = git@github.com:") ||
                line.TrimStart().StartsWith("url = ssh://git@github.com/"));
            string url = (ssh ? "git@github.com:" : "https://github.com/") + Repository;
            var start = new ProcessStartInfo("git",
                $"-c advice.detachedHead=false clone --quiet --depth 1 --single-branch --branch {Version} {url} \"{cache}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true
            };
            // Only the explicit retry menu may prompt for a Git login.
            if (!interactive)
            {
                start.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
                start.EnvironmentVariables["GCM_INTERACTIVE"] = "never";
                if (ssh) start.EnvironmentVariables["GIT_SSH_COMMAND"] = "ssh -o BatchMode=yes -o StrictHostKeyChecking=yes";
            }
            using var git = Process.Start(start);
            git.BeginErrorReadLine();
            try
            {
                var elapsed = Stopwatch.StartNew();
                while (!git.WaitForExit(200))
                {
                    if (elapsed.Elapsed.TotalSeconds > 60 || (!Application.isBatchMode &&
                        EditorUtility.DisplayCancelableProgressBar("Lunar Escape", "同步原版指挥官 Eric 001…", .5f)))
                    {
                        git.Kill();
                        return false;
                    }
                }
                return git.ExitCode == 0;
            }
            finally { if (!Application.isBatchMode) EditorUtility.ClearProgressBar(); }
        }
    }
}
