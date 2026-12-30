#nullable enable
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Atomic JSON Persistence Engine for Personal / Party Host Worlds:
///   - Writes UTF-8 indented JSON to &lt;target&gt;.tmp -> verifies deserialization -> atomically replaces &lt;target&gt;
///   - Default Godot runtime path: user://saves/host_world_&lt;slot&gt;.json
///   - Pure OS-path overloads (SaveAtomicToPath / TryLoadFromPath) run cleanly in dotnet fsi (W_T10).
/// </summary>
public static class HostWorldSaveService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string GetDefaultSlotOsPath(string slotName = "slot1")
    {
        string safeSlot = string.IsNullOrWhiteSpace(slotName) ? "slot1" : slotName.Trim();
        return ProjectSettings.GlobalizePath($"user://saves/host_world_{safeSlot}.json");
    }

    public static bool SaveAtomicToPath(string fullOsPath, WorldProgressState state, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(fullOsPath))
        {
            error = "저장 경로가 비어 있습니다.";
            return false;
        }

        string tmpPath = fullOsPath + ".tmp";
        try
        {
            string? dir = Path.GetDirectoryName(fullOsPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            HostWorldSaveData snapshot = state.CreateSnapshot();
            string json = JsonSerializer.Serialize(snapshot, JsonOpts);

            // 1) Write full payload to sibling .tmp file and flush to OS
            File.WriteAllText(tmpPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            // 2) Verify .tmp parses cleanly before touching the live save slot
            string verifyRaw = File.ReadAllText(tmpPath, Encoding.UTF8);
            HostWorldSaveData? verified = JsonSerializer.Deserialize<HostWorldSaveData>(verifyRaw, JsonOpts);
            if (verified == null || string.IsNullOrWhiteSpace(verified.InviteCode))
            {
                error = "임시 세이브 검증 실패";
                TryDeleteQuiet(tmpPath);
                return false;
            }

            // 3) Atomic replace (overwrite: true supported on .NET 10 / Windows)
            File.Move(tmpPath, fullOsPath, overwrite: true);
            state.LastSavedAtUtc = snapshot.SavedAtUtc;
            return true;
        }
        catch (Exception ex)
        {
            TryDeleteQuiet(tmpPath);
            error = $"세이브 오류: {ex.Message}";
            return false;
        }
    }

    public static bool TryLoadFromPath(string fullOsPath, WorldProgressState targetState, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(fullOsPath) || !File.Exists(fullOsPath))
        {
            error = "저장된 호스트 월드 파일이 없습니다.";
            return false;
        }

        try
        {
            string raw = File.ReadAllText(fullOsPath, Encoding.UTF8);
            HostWorldSaveData? dto = JsonSerializer.Deserialize<HostWorldSaveData>(raw, JsonOpts);
            if (dto == null)
            {
                error = "세이브 파일 형식이 올바르지 않습니다.";
                return false;
            }

            targetState.RestoreFromSnapshot(dto);
            return true;
        }
        catch (Exception ex)
        {
            error = $"로드 오류: {ex.Message}";
            return false;
        }
    }

    private static void TryDeleteQuiet(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Ignore cleanup failure
        }
    }
}
