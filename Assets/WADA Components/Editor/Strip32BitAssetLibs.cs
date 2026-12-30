#if UNITY_ANDROID
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// Meta's OVRPlugin.aar and SDKTelemetry.aar contain 32-bit libraries under assets/lib/armeabi-v7a.
/// Gradle's abiFilters only apply to real native libraries (jni/), not to assets, so these files end up
/// in ARM64-only APKs and Meta's store review flags them.
///
/// This removes them from the AAR copies in the generated Gradle project, never from the originals in
/// Assets, and stops the build if any are left.
/// </summary>
public class Strip32BitAssetLibs : IPostGenerateGradleAndroidProject
{
    private static readonly string[] Abis32Bit = { "armeabi", "armeabi-v7a", "x86" };

    // Run after the other hooks, including Meta's OVRGradleGeneration (99999).
    public int callbackOrder => 100000;

    // path is the unityLibrary folder of the generated Gradle project.
    public void OnPostGenerateGradleAndroidProject(string path)
    {
        if (PlayerSettings.Android.targetArchitectures != AndroidArchitecture.ARM64)
        {
            return;
        }

        List<string> remaining;
        try
        {
            foreach (string aar in FindAars(path))
            {
                int removed = StripAar(aar);
                if (removed > 0)
                {
                    Debug.Log($"[Strip32BitAssetLibs] Removed {removed} 32-bit files from {Path.GetFileName(aar)}");
                }
            }

            remaining = FindRemaining(path);
        }
        catch (Exception e)
        {
            throw new BuildFailedException($"[Strip32BitAssetLibs] Could not strip 32-bit files: {e}");
        }

        if (remaining.Count > 0)
        {
            throw new BuildFailedException(
                "[Strip32BitAssetLibs] 32-bit files would end up in this ARM64-only build:\n" +
                string.Join("\n", remaining));
        }
    }

    public static List<string> FindAars(string path)
    {
        // Skip Gradle's own output folders.
        return Directory.GetFiles(path, "*.aar", SearchOption.AllDirectories)
            .Where(file => !file.Substring(path.Length).Replace('\\', '/').Contains("/build/"))
            .ToList();
    }

    public static int StripAar(string aar)
    {
        if (Find32BitAssets(aar).Count == 0)
        {
            return 0;
        }

        // Write a new archive and swap it in, so that the original is safe even if Unity linked the file.
        // Not ZipArchiveMode.Update: Unity's Mono writes invalid records for empty entries in that mode.
        string temp = aar + ".tmp";
        int removed = 0;
        using (var input = new FileStream(aar, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var source = new ZipArchive(input, ZipArchiveMode.Read))
        using (var output = new FileStream(temp, FileMode.Create, FileAccess.ReadWrite))
        using (var target = new ZipArchive(output, ZipArchiveMode.Create))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                if (Is32BitAsset(entry.FullName))
                {
                    removed++;
                    continue;
                }

                ZipArchiveEntry copy = target.CreateEntry(entry.FullName);
                copy.LastWriteTime = entry.LastWriteTime;
                if (entry.Length == 0)
                {
                    continue;
                }

                using (Stream from = entry.Open())
                using (Stream to = copy.Open())
                {
                    from.CopyTo(to);
                }
            }
        }

        File.Delete(aar);
        File.Move(temp, aar);
        return removed;
    }

    public static List<string> FindRemaining(string path)
    {
        var remaining = new List<string>();

        foreach (string aar in FindAars(path))
        {
            remaining.AddRange(Find32BitAssets(aar).Select(entry => $"{aar}: {entry}"));
        }

        string assets = Path.Combine(path, "src/main/assets");
        if (Directory.Exists(assets))
        {
            remaining.AddRange(Directory.GetFiles(assets, "*", SearchOption.AllDirectories)
                .Where(file => Is32BitAsset("assets" + file.Substring(assets.Length))));
        }

        return remaining;
    }

    private static List<string> Find32BitAssets(string aar)
    {
        using (var stream = new FileStream(aar, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            return zip.Entries.Select(e => e.FullName).Where(Is32BitAsset).ToList();
        }
    }

    // True for anything inside a 32-bit ABI folder below assets/.
    private static bool Is32BitAsset(string entryPath)
    {
        string[] parts = entryPath.Replace('\\', '/').Split('/');
        return parts[0] == "assets" && parts.Skip(1).Take(parts.Length - 2).Any(part => Abis32Bit.Contains(part));
    }
}
#endif
