using Common.Core.Collections;
using Spark.Services;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
////////////////
namespace Spark;

/// <summary>
/// Manages LoRA discovery, download, tag building, and trigger word storage.
/// Trigger words are persisted in lora_triggers.json so they survive across sessions
/// and are available even when LoRAs were manually downloaded outside the browser.
/// </summary>
sealed class LoraService
{
    readonly ImageGenerator m_generator;
    readonly CivitAiClient m_civitAi;
    readonly string m_triggersPath;
    Map<string, string> m_triggers = [];
    string m_currentTriggerWords = "";
    string m_selectedLora = "Loading…";

    public ObservableCollection<string> AvailableLoras { get; } = ["Loading…"];

    public string SelectedLora
    {
        get => m_selectedLora;
        set => m_selectedLora = value ?? "(none)";
    }

    public double LoraWeight { get; set; } = 0.8;

    /// <summary>
    /// Raised after the LoRA list has been repopulated so panels can restore
    /// their independent selections.
    /// </summary>
    public event Action? LorasReloaded;

    public string CurrentTriggerWords
    {
        get => m_currentTriggerWords;
        set
        {
            m_currentTriggerWords = value;
            // Persist the edit
            if (SelectedLora != "(none)" && !string.IsNullOrWhiteSpace(SelectedLora))
            {
                if (value.Length > 0)
                    m_triggers[SelectedLora] = value;
                else
                    m_triggers.Remove(SelectedLora);
                SaveTriggers();
            }
        }
    }

    public LoraService(ImageGenerator generator, CivitAiClient civitAi)
    {
        m_generator = generator;
        m_civitAi = civitAi;
        m_triggersPath = Path.Combine(AppContext.BaseDirectory, "lora_triggers.json");
        LoadTriggers();
    }

    public ImageGenerator Generator => m_generator;

    public void RefreshTriggerWords()
    {
        m_currentTriggerWords = m_triggers[SelectedLora] ?? "";
    }

    public void SetTriggerWords(string loraName, string triggerWords)
    {
        if (string.IsNullOrWhiteSpace(loraName)) return;
        if (triggerWords.Length > 0)
            m_triggers[loraName] = triggerWords;
        else
            m_triggers.Remove(loraName);
        SaveTriggers();
    }

    public string GetTriggerWords(string loraName)
    {
        return m_triggers[loraName] ?? "";
    }

    public void LoadLoras(Action<string> log)
    {
        Task.Run(async () =>
        {
            List<LoraInfo> loras = await m_generator.GetAvailableLoras(forceRefresh: true);

            // Fetch missing trigger words from CivitAI for any lora that has a hash
            int fetched = await FetchMissingTriggerWordsAsync(loras, log);

            Dispatch(() =>
            {
                string previousSelection = SelectedLora;
                AvailableLoras.Clear();
                AvailableLoras.Add("(none)");
                foreach (LoraInfo lora in loras)
                    AvailableLoras.Add(lora.Name);

                SelectedLora = AvailableLoras.Contains(previousSelection)
                    ? previousSelection : "(none)";
                RefreshTriggerWords();
                LorasReloaded?.Invoke();

                string extra = fetched > 0 ? $", fetched {fetched} trigger words from CivitAI" : "";
                log($"Found {loras.Count} LoRAs{extra}");
            });
        });
    }

    public void DownloadLora(string url, Action<string> log)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        string fileName;
        try { fileName = Path.GetFileName(new Uri(url).LocalPath); }
        catch { fileName = "downloaded_lora"; }
        if (!fileName.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase))
            fileName += ".safetensors";

        Task.Run(async () =>
        {
            bool ok = await m_generator.DownloadLoraAsync(url, fileName,
                msg => Dispatch(() => log(msg)));
            if (ok) LoadLoras(log);
        });
    }

    public string? BuildLoraTag()
    {
        if (SelectedLora == "(none)" || string.IsNullOrWhiteSpace(SelectedLora))
            return null;
        return $"<lora:{SelectedLora}:{LoraWeight:F1}>";
    }

    public (string? loraName, string? triggerWords) BrowseAndInstall(Action<string> log)
    {
        LoraBrowserDialog dialog = new(m_generator, this, m_civitAi, log);
        dialog.ShowDialog();
        if (dialog.InstalledLoraName is not null && dialog.InstalledTriggerWords is { Length: > 0 })
            SetTriggerWords(dialog.InstalledLoraName, dialog.InstalledTriggerWords);
        return (dialog.InstalledLoraName, dialog.InstalledTriggerWords);
    }

    async Task<int> FetchMissingTriggerWordsAsync(List<LoraInfo> loras, Action<string> log)
    {
        int fetched = 0;
        foreach (LoraInfo lora in loras)
        {
            if (lora.Path.Length == 0 || !File.Exists(lora.Path)) continue;
            string existing = m_triggers[lora.Name] ?? "";
            if (existing.Length > 0) continue;

            string hash = await ComputeFileHashAsync(lora.Path);
            if (hash.Length == 0) continue;

            string words = await m_civitAi.GetTriggerWordsByHashAsync(hash);
            if (words.Length == 0) continue;

            m_triggers[lora.Name] = words;
            fetched++;
            Dispatch(() => log($"  ↳ {lora.Name}: {words}"));
        }

        if (fetched > 0) SaveTriggers();
        return fetched;
    }

    static async Task<string> ComputeFileHashAsync(string filePath)
    {
        try
        {
            using SHA256 sha = SHA256.Create();
            using FileStream stream = File.OpenRead(filePath);
            byte[] hashBytes = await Task.Run(() => sha.ComputeHash(stream));
            return Convert.ToHexString(hashBytes);
        }
        catch { return ""; }
    }

    void LoadTriggers()
    {
        if (!File.Exists(m_triggersPath)) return;
        try
        {
            string json = File.ReadAllText(m_triggersPath);
            m_triggers = JsonSerializer.Deserialize<Map<string, string>>(json) ?? [];
        }
        catch { m_triggers = []; }
    }

    void SaveTriggers()
    {
        try
        {
            string json = JsonSerializer.Serialize(m_triggers, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(m_triggersPath, json);
        }
        catch { /* non-fatal */ }
    }

    static void Dispatch(Action action)
        => System.Windows.Application.Current.Dispatcher.Invoke(action);
}
