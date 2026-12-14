using System;
using System.IO;
using UnityEngine;

[Serializable]
internal sealed class NpcMemoryData
{
    public string summary = string.Empty;
    public string updatedAtUtc = string.Empty;
}

/// <summary>
/// Persistencia local simples para a memoria de longo prazo do NPC Ian (Parte C).
/// Armazena um resumo de uma frase em Application.persistentDataPath (fora do repositorio Git).
/// </summary>
public static class NpcMemoryStore
{
    private const string FileName = "npc_ian_memory.json";

    public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

    public static string LoadSummary()
    {
        try
        {
            string path = FilePath;
            if (!File.Exists(path))
                return string.Empty;

            string raw = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;

            NpcMemoryData data = JsonUtility.FromJson<NpcMemoryData>(raw);
            if (data == null || string.IsNullOrWhiteSpace(data.summary))
                return string.Empty;

            return NormalizeSingleLine(data.summary);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[NpcMemoryStore] Falha ao ler memoria local; iniciando sem memoria: " + ex.Message);
            return string.Empty;
        }
    }

    public static bool SaveSummary(string summary)
    {
        string clean = NormalizeSingleLine(summary);
        if (string.IsNullOrWhiteSpace(clean))
            return false;

        try
        {
            string path = FilePath;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            NpcMemoryData data = new NpcMemoryData
            {
                summary = clean,
                updatedAtUtc = DateTime.UtcNow.ToString("o")
            };

            File.WriteAllText(path, JsonUtility.ToJson(data, true));
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[NpcMemoryStore] Falha ao salvar memoria local: " + ex.Message);
            return false;
        }
    }

    public static void ClearSummary()
    {
        try
        {
            string path = FilePath;
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[NpcMemoryStore] Falha ao limpar memoria local: " + ex.Message);
        }
    }

    public static string NormalizeSingleLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        return text
            .Replace("\r", " ")
            .Replace("\n", " ")
            .Trim();
    }
}
